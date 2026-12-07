import os
import subprocess
import threading
import time
import uuid
from concurrent.futures import ThreadPoolExecutor

import requests
from psycopg.types.json import Jsonb

from resources import LAB, lag, snapshot, usage
from storage import database, delivery

BASE = 7210 if LAB else 7100
lock = threading.RLock()
active = None
stop = threading.Event()


def endpoint(offset, path):
    return f"http://127.0.0.1:{BASE + offset}{path}"


def start(profile, token):
    global active
    for field, default, maximum in (
        ("rate", 5, 100),
        ("step", 5, 100),
        ("stage", 15, 300),
        ("ceiling", 50, 100),
    ):
        value = profile.setdefault(field, default)
        if type(value) != int or not 1 <= value <= maximum:
            raise ValueError("Revisa tasa, incremento, máximo y duración de etapa.")
    if profile.get("mode") not in ("constant", "stepped") or profile.get(
        "minutes"
    ) not in (0, 1, 5):
        raise ValueError("Duración o modalidad inválida.")
    if profile["mode"] == "stepped" and profile["ceiling"] < profile["rate"]:
        raise ValueError("El máximo es menor que la tasa inicial.")
    with lock:
        if active:
            raise ValueError("Ya hay una ejecución abierta.")
        profile["environment"] = "Docker" if LAB else "Visual Studio"
        config = snapshot()
        if LAB:
            for port in range(5):
                requests.get(endpoint(port, "/health"), timeout=4).raise_for_status()
            assigned = lag()[1]
            expected = sum(item["service"] == "monitoreo-api" for item in config)
            if assigned != expected:
                raise ValueError(
                    f"Kafka tiene {assigned} consumidores con particiones asignadas de {expected}. Espera al balanceo antes de iniciar."
                )
        run = str(uuid.uuid4())
        with database() as db:
            db.execute(
                "INSERT INTO lab.experiments(id,state,profile,resources) VALUES (%s,'En curso',%s,%s)",
                (run, Jsonb(profile), Jsonb(config)),
            )
        active = run
        stop.clear()
        threading.Thread(
            target=execute, args=(run, profile, config, token), daemon=True
        ).start()
        return run


def batch(run, count, p, token):
    params = {
        k: p[k]
        for k in (
            "includeFirstName",
            "includeLastName",
            "includeIp",
            "includeDeviceType",
            "anonymizeName",
            "anonymizeIp",
        )
        if k in p
    }
    params.update(
        name="lab-" + run, count=count, concurrency=min(10, count), intervalMs=0
    )
    r = requests.post(
        endpoint(1, "/api/simulations"),
        headers={"Authorization": token},
        json=params,
        timeout=30,
    )
    if r.status_code == 401:
        auth = requests.post(
            endpoint(0, "/api/auth/token"),
            json={
                "username": os.getenv("TBJ_WORKER_USER", "Superadmin"),
                "password": os.environ.get("TBJ_WORKER_PASSWORD", "Passw0rd"),
            },
            timeout=5,
        )
        auth.raise_for_status()
        token = "Bearer " + auth.json()["accessToken"]
        r = requests.post(
            endpoint(1, "/api/simulations"),
            headers={"Authorization": token},
            json=params,
            timeout=30,
        )
    r.raise_for_status()
    return r.json()["accepted"], token


def sample(run, config, attempted, accepted, failed, target):
    row = delivery(run)
    report = dict(
        **row,
        attempted=attempted,
        accepted=accepted,
        failedBatches=failed,
        target=target,
        usage=[],
        alerts=[],
    )
    if LAB or config:
        try:
            report["usage"] = usage(config)
        except (
            RuntimeError,
            OSError,
            subprocess.SubprocessError,
            ValueError,
            KeyError,
            AttributeError,
        ):
            report["resourceError"] = "Muestra de recursos no disponible"
    try:
        report["lag"], report["consumers"] = lag()
    except (
        RuntimeError,
        OSError,
        subprocess.SubprocessError,
        ValueError,
        KeyError,
        AttributeError,
    ):
        report["lag"] = None
    return report


def execute(run, p, config, token):
    global active
    started = time.monotonic()
    attempted = accepted = failed = 0
    pending = set()
    previous = {}
    open_alerts = set()
    thresholds = p.get("thresholds", {})

    def persist(report):
        conditions = {}
        for u in report["usage"]:
            for k, used, limit in (
                ("CPU", "cpuUsed", "cpu"),
                ("RAM", "ramUsed", "ram"),
            ):
                if u[limit]:
                    conditions[f"{k} · {u['service']} · {u['instance']}"] = 100 * u[
                        used
                    ] / u[limit] >= thresholds.get("resource", 85)
        if report.get("lag") is not None:
            conditions["Pendientes en Kafka"] = report["lag"] >= thresholds.get(
                "lag", 100
            )
        if report["p95"] is not None:
            conditions["Demora p95"] = report["p95"] >= thresholds.get("latency", 2000)
        for name, on in conditions.items():
            previous[name] = previous.get(name, 0) + 1 if on else 0
            if previous[name] >= 2:
                open_alerts.add(name)
            if not on:
                open_alerts.discard(name)
        report["alerts"] = sorted(open_alerts)
        report["elapsed"] = round(time.monotonic() - started, 1)
        with database() as db:
            db.execute(
                "INSERT INTO lab.samples(id,sample) VALUES (%s,%s)",
                (run, Jsonb(report)),
            )
            db.execute(
                "UPDATE lab.experiments SET result=%s WHERE id=%s", (Jsonb(report), run)
            )

    def collect(done):
        nonlocal failed, accepted, token
        for future in done:
            try:
                n, token = future.result()
                accepted += n
            except requests.RequestException:
                failed += 1

    state = "Interrumpida"
    try:
        with (
            ThreadPoolExecutor(max_workers=4) as sends,
            ThreadPoolExecutor(max_workers=1) as observer,
        ):
            measurement = None
            next_sample = next_send = started
            while not stop.is_set():
                now = time.monotonic()
                elapsed = now - started
                if p["minutes"] and elapsed >= p["minutes"] * 60:
                    break
                rate = (
                    p["rate"]
                    if p["mode"] == "constant"
                    else min(
                        p["ceiling"], p["rate"] + int(elapsed // p["stage"]) * p["step"]
                    )
                )
                done = {f for f in pending if f.done()}
                collect(done)
                pending -= done
                if now >= next_send:
                    if len(pending) < 4:
                        pending.add(sends.submit(batch, run, rate, p, token))
                        attempted += rate
                    next_send = now + 1
                if measurement and measurement.done():
                    persist(measurement.result())
                    measurement = None
                if now >= next_sample and not measurement:
                    measurement = observer.submit(
                        sample, run, config, attempted, accepted, failed, rate
                    )
                    next_sample = now + 15
                stop.wait(0.05)
            with database() as db:
                db.execute(
                    "UPDATE lab.experiments SET state='Cerrando' WHERE id=%s", (run,)
                )
            sending_seconds = time.monotonic() - started
            collect(pending)
            if measurement:
                persist(measurement.result())
        deadline = time.monotonic() + 30
        while time.monotonic() < deadline and delivery(run)["stored"] < accepted:
            time.sleep(0.5)
        final = sample(run, config, attempted, accepted, failed, 0)
        final["actualRate"] = round(attempted / max(sending_seconds, 0.001), 2)
        with database() as db:
            final["concurrentMobile"] = db.execute(
                """SELECT count(*) n FROM telemetry.mobility_events e
                JOIN lab.experiments x ON x.id=%s AND e.inserted_at BETWEEN x.started AND now()
                WHERE e.source='mobile'""",
                (run,),
            ).fetchone()["n"]
        persist(final)
        state = (
            "Completa"
            if final["stored"] == accepted == attempted and not failed
            else "Parcial"
        )
    finally:
        with lock:
            try:
                with database() as db:
                    db.execute(
                        "UPDATE lab.experiments SET state=%s, ended=now() WHERE id=%s",
                        (state, run),
                    )
            finally:
                active = None
