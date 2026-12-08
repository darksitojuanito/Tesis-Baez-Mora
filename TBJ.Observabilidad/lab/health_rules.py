"""Independent resource sampling and versioned alarm policies."""

import logging
import math
import threading
import time
from datetime import datetime, timezone

from psycopg.types.json import Jsonb

import resources
from storage import database

MODE = "docker" if resources.LAB else "visual"
LOCK = threading.RLock()
CACHE = {}
LEVELS = ["normal", "warning", "critical"]
LABEL = {
    "normal": "Recuperado",
    "warning": "Advertencia",
    "critical": "Crítico",
    "unknown": "Sin medición",
}


def initialize():
    with database() as db:
        db.execute("""
          CREATE TABLE IF NOT EXISTS lab.resource_rules(
            mode text NOT NULL, revision integer NOT NULL, rules jsonb NOT NULL,
            saved timestamptz DEFAULT now(), PRIMARY KEY(mode,revision));
          CREATE TABLE IF NOT EXISTS lab.resource_state(
            mode text PRIMARY KEY, revision integer NOT NULL, states jsonb NOT NULL);
          CREATE TABLE IF NOT EXISTS lab.resource_notices(
            id uuid PRIMARY KEY DEFAULT gen_random_uuid(), stamp timestamptz DEFAULT now(),
            mode text NOT NULL, service text NOT NULL, level text NOT NULL, message text NOT NULL);
          CREATE TABLE IF NOT EXISTS lab.zone_operations(
            operation uuid PRIMARY KEY, zone_id uuid NOT NULL, revision bigint NOT NULL);
          ALTER TABLE lab.zones ADD COLUMN IF NOT EXISTS revision bigint DEFAULT 1 NOT NULL;
        """)
        for mode in ("visual", "docker"):
            rules = {
                s: {
                    k: {
                        "enabled": True,
                        "unit": "percent",
                        "reference": ref,
                        "warning": 75,
                        "critical": 90,
                        "margin": 5,
                    }
                    for k, ref in [("cpu", 1), ("ram", 512)]
                }
                for s in resources.SERVICES
            }
            db.execute(
                "INSERT INTO lab.resource_rules(mode,revision,rules) VALUES (%s,1,%s) ON CONFLICT DO NOTHING",
                (mode, Jsonb(rules)),
            )


def policy(mode):
    if mode not in ("visual", "docker"):
        raise ValueError("Entorno inválido.")
    with database() as db:
        return db.execute(
            "SELECT * FROM lab.resource_rules WHERE mode=%s ORDER BY revision DESC LIMIT 1",
            (mode,),
        ).fetchone()


def validate(rules):
    if not isinstance(rules, dict) or set(rules) != set(resources.SERVICES):
        raise ValueError("Guarda los seis servicios.")
    for service, metrics in rules.items():
        if not isinstance(metrics, dict) or set(metrics) != {"cpu", "ram"}:
            raise ValueError("Falta CPU o RAM.")
        for name, r in metrics.items():
            if (
                not isinstance(r, dict)
                or r["unit"] not in ("percent", "absolute")
                or type(r["enabled"]) is not bool
            ):
                raise ValueError("Unidad inválida.")
            if not all(
                type(r[k]) in (int, float) and math.isfinite(r[k])
                for k in ("warning", "critical", "reference", "margin")
            ) or not (
                0 <= r["margin"] < r["warning"] < r["critical"] and r["reference"] > 0
            ):
                raise ValueError(
                    f"{service} · {name}: exige 0 ≤ margen < advertencia < crítico y referencia positiva."
                )


def save(data):
    mode = data["mode"]
    validate(data["rules"])
    with LOCK:
        current = policy(mode)
        if data["revision"] != current["revision"]:
            raise ValueError("La configuración cambió. Recarga antes de guardar.")
        if current["rules"] == data["rules"]:
            return current
        with database() as db:
            db.execute(
                "INSERT INTO lab.resource_rules(mode,revision,rules) VALUES (%s,%s,%s)",
                (mode, current["revision"] + 1, Jsonb(data["rules"])),
            )
        CACHE.pop(mode, None)
        return policy(mode)


def transition(previous, value, rule):
    old = previous.get("level", "normal")
    threshold = rule["critical"] if old == "critical" else rule["warning"]
    level = (
        "critical"
        if value >= rule["critical"]
        else "warning"
        if value >= rule["warning"]
        else "normal"
    )
    if LEVELS.index(level) < LEVELS.index(old) and value > threshold - rule["margin"]:
        level = old
    streak = previous.get("streak", 0) + 1 if previous.get("candidate") == level else 1
    changed = streak >= 2 and old != level
    return {
        "level": level if changed else old,
        "candidate": level,
        "streak": min(streak, 2),
    }, changed


def evaluate(rows, config, prior):
    states = {}
    events = []
    for row in rows:
        service = row["service"]
        row["levels"] = {}
        for metric, unit in (("cpu", "núcleos"), ("ram", "MiB")):
            rule = config["rules"][service][metric]
            if not rule["enabled"]:
                continue
            val = row[metric + "Used"]
            base = row[metric] or rule["reference"]
            if rule["unit"] == "percent":
                val = 100 * val / base
                unit = "%"
            key = service + "/" + row["instance"] + "/" + metric
            old = prior.get(key, {})
            current, changed = transition(old, val, rule)
            states[key] = current
            level = current["level"]
            row["levels"][metric] = level
            if changed:
                limit = rule[
                    "critical"
                    if level == "critical"
                    or (level == "normal" and old.get("level") == "critical")
                    else "warning"
                ]
                events.append(
                    (
                        service,
                        level,
                        f"{LABEL[level]} · {service} · {row['instance']} · {metric.upper()} {val:.2f} {unit} · umbral {limit} {unit}",
                    )
                )
        row["level"] = max(row["levels"].values(), key=LEVELS.index, default="normal")
    # Missing measurements interrupt the streak without generating a recovery.
    for key, old in prior.items():
        if key not in states and old["level"] != "normal":
            states[key] = {**old, "streak": 0}
    return states, events


def sample(mode):
    cfg = policy(mode)
    rows = (
        resources.development()
        if mode == "visual"
        else resources.usage(resources.snapshot("docker"))
    )
    with LOCK, database() as db:
        if policy(mode)["revision"] != cfg["revision"]:
            return
        previous = db.execute(
            "SELECT states FROM lab.resource_state WHERE mode=%s AND revision=%s",
            (mode, cfg["revision"]),
        ).fetchone()
        states, events = evaluate(rows, cfg, previous["states"] if previous else {})
        db.execute(
            """INSERT INTO lab.resource_state VALUES (%s,%s,%s) ON CONFLICT(mode)
          DO UPDATE SET revision=excluded.revision,states=excluded.states""",
            (mode, cfg["revision"], Jsonb(states)),
        )
        for service, level, message in events:
            db.execute(
                "INSERT INTO lab.resource_notices(mode,service,level,message) VALUES (%s,%s,%s,%s)",
                (mode, service, level, message),
            )
        CACHE[mode] = {
            "rows": rows,
            "at": datetime.now(timezone.utc).isoformat(),
            "revision": cfg["revision"],
            "time": time.monotonic(),
        }


def latest(mode):
    if mode not in ("visual", "docker"):
        raise ValueError("Entorno inválido.")
    with LOCK:
        snapshot = CACHE.get(mode)
        if not snapshot or time.monotonic() - snapshot["time"] > 35:
            return {
                "rows": [],
                "at": None,
                "states": dict.fromkeys(resources.SERVICES, "unknown"),
            }
        levels = {
            s: max(
                (r["level"] for r in snapshot["rows"] if r["service"] == s),
                key=LEVELS.index,
                default="unknown",
            )
            for s in resources.SERVICES
        }
        return {
            "rows": snapshot["rows"],
            "at": snapshot["at"],
            "states": levels,
            "revision": snapshot["revision"],
        }


def monitor():
    while True:
        start = time.monotonic()
        for mode in (MODE, "docker" if MODE == "visual" else "visual"):
            try:
                sample(mode)
            except Exception:
                logging.getLogger(__name__).exception("No se pudo medir %s", mode)
                with LOCK:
                    CACHE.pop(mode, None)
        time.sleep(max(1, 15 - (time.monotonic() - start)))
