"""Only operate on the explicit local Compose project and its six application services."""

import json
import os
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
PROJECT = "tbj-laboratorio"
SERVICES = (
    "auth-api",
    "generador-api",
    "mensajesgateway-api",
    "monitoreo-api",
    "graficador-api",
    "coreui",
)
LAB = os.getenv("TBJ_MODE") == "docker"
TOPIC = "mobility.lab.v1" if LAB else "mobility.events.v1"
GROUP = "tbj-lab-monitoring" if LAB else "tbj-monitoring-v1"
COMPOSE = [
    "compose",
    "-p",
    PROJECT,
    "-f",
    "docker/docker-compose.apps.yml",
    "-f",
    "lab/compose.lab.yml",
]


def docker(*args, timeout=25):
    run = subprocess.run(
        ["docker", *args],
        cwd=ROOT,
        capture_output=True,
        text=True,
        timeout=timeout,
        check=False,
    )
    if run.returncode:
        raise RuntimeError(
            "Docker no completó la operación: " + run.stderr.strip()[-350:]
        )
    return run.stdout.strip()


def containers(service=None):
    args = ["ps", "-q", "--filter", "label=com.docker.compose.project=" + PROJECT]
    if service:
        args += ["--filter", "label=com.docker.compose.service=" + service]
    ids = docker(*args).split()
    if not ids:
        return []
    return [
        x
        for x in json.loads(docker("inspect", *ids))
        if x["Config"]["Labels"].get("com.docker.compose.service") in SERVICES
    ]


def development():
    import time

    import psutil

    # Match only processes serving this checkout, including dotnet <project>.dll.
    listeners = {
        c.pid: c.laddr.port
        for c in psutil.net_connections(kind="tcp")
        if c.status == psutil.CONN_LISTEN and 7100 <= c.laddr.port <= 7105
    }
    rows = []
    for pid, port in listeners.items():
        try:
            proc = psutil.Process(pid)
            service = SERVICES[port - 7100]
            name = service.replace("-", ".")
            paths = [proc.exe(), *proc.cmdline()[1:3]]
            if not any(
                Path(a).stem.lower() == name
                and Path(a).resolve().is_relative_to(ROOT / "src")
                for a in paths
            ):
                continue
            proc.cpu_percent()
            rows.append((proc, service))
        except (psutil.Error, OSError, ValueError):
            continue
    time.sleep(0.45)
    data = []
    for proc, service in rows:
        try:
            data.append(
                {
                    "service": service,
                    "instance": "PID " + str(proc.pid),
                    "cpu": 0,
                    "ram": 0,
                    "mode": "visual",
                    "cpuUsed": proc.cpu_percent() / 100,
                    "ramUsed": round(proc.memory_info().rss / 1048576, 1),
                }
            )
        except psutil.Error:
            continue
    return sorted(data, key=lambda r: r["service"])


def snapshot(mode=None):
    if mode == "visual" or (mode is None and not LAB):
        return development()
    result = []
    for c in containers():
        h = c["HostConfig"]
        result.append(
            {
                "service": c["Config"]["Labels"]["com.docker.compose.service"],
                "instance": c["Id"][:12],
                "cpu": h["NanoCpus"] / 1e9,
                "ram": h["Memory"] // 1048576,
            }
        )
    if mode is None and {item["service"] for item in result} != set(SERVICES):
        raise RuntimeError("Hay servicios de laboratorio detenidos.")
    return result


def usage(config):
    if config and config[0].get("mode") == "visual":
        return development()
    if not config:
        return []
    by_id = {r["instance"]: r for r in config}
    lines = docker(
        "stats", "--no-stream", "--format", "{{json .}}", *by_id
    ).splitlines()
    result = []
    for line in lines:
        s = json.loads(line)
        r = by_id[s["ID"][:12]]
        value, unit = split_size(s["MemUsage"].split("/")[0].strip().replace(" ", ""))
        ram = (
            float(value)
            * {"GiB": 1024, "MiB": 1, "KiB": 1 / 1024, "B": 1 / 1048576}[unit]
        )
        result.append(
            dict(
                **r, cpuUsed=float(s["CPUPerc"].strip("%")) / 100, ramUsed=round(ram, 1)
            )
        )
    return result


def split_size(value):
    import re

    return re.fullmatch(r"([0-9.]+)([A-Za-z]+)", value).groups()


def partitions():
    topic = docker(
        "exec",
        "tbj-observability-kafka-1",
        "kafka-topics",
        "--bootstrap-server",
        "kafka:9092",
        "--describe",
        "--topic",
        TOPIC,
    )
    import re

    return int(re.search(r"PartitionCount:\s*(\d+)", topic).group(1))


def lag():
    text = docker(
        "exec",
        "tbj-observability-kafka-1",
        "kafka-consumer-groups",
        "--bootstrap-server",
        "kafka:9092",
        "--describe",
        "--group",
        GROUP,
    )
    rows = [
        line.split() for line in text.splitlines() if line.split()[:2] == [GROUP, TOPIC]
    ]
    valid = [r for r in rows if len(r) > 6 and r[5].isdigit()]
    consumers = len({r[6] for r in rows if len(r) > 6 and r[6] != "-"})
    return (sum(int(r[5]) for r in valid) if valid else None, consumers)


def configure(service, cpu, ram, replicas):
    if not LAB:
        raise ValueError("Selecciona el laboratorio Docker.")
    if (
        service not in SERVICES
        or cpu not in (0.25, 0.5, 1, 2, 4)
        or ram not in (128, 256, 512, 1024, 2048)
    ):
        raise ValueError("Configuración fuera de los límites del laboratorio.")
    if replicas not in (1, 2, 3, 4) or (
        replicas > 1 and service not in ("mensajesgateway-api", "monitoreo-api")
    ):
        raise ValueError("El balanceo admite réplicas de Gateway y Monitoreo.")
    if service == "monitoreo-api" and replicas > 1 and replicas > partitions():
        raise ValueError("Hay menos particiones Kafka que réplicas solicitadas.")
    docker(
        *COMPOSE,
        "up",
        "-d",
        "--no-deps",
        "--no-recreate",
        "--scale",
        f"{service}={replicas}",
        service,
        timeout=90,
    )
    ids = [c["Id"] for c in containers(service)]
    if len(ids) != replicas:
        raise RuntimeError("Docker aún no tiene todas las réplicas activas.")
    docker(
        "update",
        "--cpus",
        str(cpu),
        "--memory",
        str(ram) + "m",
        "--memory-swap",
        str(ram * 2) + "m",
        *ids,
    )
    actual = snapshot()
    if any(
        c["ram"] != ram or c["cpu"] != cpu for c in actual if c["service"] == service
    ):
        raise RuntimeError("Los límites efectivos difieren de los solicitados.")
    return actual
