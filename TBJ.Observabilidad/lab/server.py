"""Local controller for TBJ laboratory. Start with scripts/laboratorio.ps1."""

import datetime
import decimal
import hmac
import json
import os
import subprocess
import threading
import uuid
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import parse_qs, urlsplit

import psycopg
import requests

import experiments as exp
import health_rules
import operations
import reports
import resources
from storage import (
    analyze,
    database,
    initialize,
    privacy,
    save_zone,
    zone_summary,
    zones,
)


def encode(obj):
    if isinstance(obj, (uuid.UUID, datetime.datetime)):
        return str(obj)
    if isinstance(obj, decimal.Decimal):
        return float(obj)
    raise TypeError(type(obj).__name__)


class Api(BaseHTTPRequestHandler):
    def handle_request(self):
        try:
            if self.command == "GET" and self.path == "/health":
                return self.reply(
                    200,
                    {
                        "service": "tbj-lab",
                        "mode": "docker" if resources.LAB else "visual",
                    },
                )
            if resources.LAB and not hmac.compare_digest(
                self.headers.get("X-Lab-Key", ""), os.environ["TBJ_LAB_KEY"]
            ):
                return self.reply(
                    403, {"error": "Controlador reservado a CoreUI del laboratorio."}
                )
            token = self.headers.get("Authorization", "")
            if not token.startswith("Bearer "):
                return self.reply(401, {"error": "Inicia sesión."})
            auth = requests.get(
                exp.endpoint(0, "/api/auth/validate"),
                headers={"Authorization": token},
                timeout=4,
            )
            if not auth.ok:
                return self.reply(401, {"error": "Sesión vencida."})
            path = urlsplit(self.path)
            args = parse_qs(path.query)
            hours = int(args.get("hours", [24])[0])
            if not 1 <= hours <= 720:
                raise ValueError("Período válido: 1 a 720 horas.")
            if self.command == "GET":
                if path.path == "/status":
                    with database() as db:
                        runs = db.execute(
                            "SELECT * FROM lab.experiments WHERE archived_at IS NULL ORDER BY started DESC LIMIT 100"
                        ).fetchall()
                    value = {
                        "mode": "Docker" if resources.LAB else "Visual Studio",
                        "active": exp.active,
                        "runs": runs,
                    }
                elif path.path == "/history":
                    with database() as db:
                        value = db.execute("""SELECT id,started,ended,state,profile->>'mode' AS mode,
                            archived_at FROM lab.experiments WHERE archived_at IS NOT NULL
                            ORDER BY started DESC""").fetchall()
                elif path.path == "/flow":
                    # Rates use a common 30-second window across all replicas.
                    expr = '{topic="' + resources.TOPIC + '"}'
                    queries = {
                        "sources": "sum by(source)(rate(tbj_events_published_total"
                        + expr
                        + "[30s]))",
                        "bytes": "sum(rate(tbj_payload_bytes_total" + expr + "[30s]))",
                        "stored": "sum(rate(tbj_events_stored_total" + expr + "[30s]))",
                    }
                    value = {}
                    for key, query in queries.items():
                        response = requests.get(
                            "http://127.0.0.1:7400/api/v1/query",
                            params={"query": query},
                            timeout=3,
                        )
                        response.raise_for_status()
                        series = response.json()["data"]["result"]
                        value[key] = (
                            {
                                row["metric"]["source"]: float(row["value"][1])
                                for row in series
                            }
                            if key == "sources"
                            else (float(series[0]["value"][1]) if series else None)
                        )
                elif path.path == "/metrics":
                    mode = args.get("mode", ["docker" if resources.LAB else "visual"])[
                        0
                    ]
                    value = health_rules.latest(mode)
                elif path.path == "/rules":
                    mode = args.get("mode", [health_rules.MODE])[0]
                    value = {
                        **health_rules.policy(mode),
                        "sample": health_rules.latest(mode),
                        "active": exp.active,
                    }
                elif path.path == "/zone-operation":
                    with database() as db:
                        value = db.execute(
                            "SELECT zone_id id,revision FROM lab.zone_operations WHERE operation=%s",
                            (uuid.UUID(args["id"][0]),),
                        ).fetchone()
                elif path.path == "/origins":
                    with database() as db:
                        value = db.execute(
                            "SELECT source,count(*) n FROM telemetry.mobility_events WHERE occurred_at BETWEEN now()-(%s * interval '1 hour') AND now() GROUP BY source",
                            (hours,),
                        ).fetchall()
                elif path.path == "/notices":
                    value = operations.notices()
                elif path.path == "/counts":
                    with database() as db:
                        value = operations.counts(db)
                elif path.path == "/combined":
                    value = operations.combined(
                        [uuid.UUID(k) for k in args["id"]], hours
                    )
                elif path.path == "/compare":
                    value = reports.compare(
                        [uuid.UUID(k) for k in args["id"]], args["format"][0]
                    )
                elif path.path == "/samples":
                    with database() as db:
                        value = db.execute(
                            "SELECT at,sample FROM lab.samples WHERE id=%s ORDER BY at",
                            (uuid.UUID(args["id"][0]),),
                        ).fetchall()
                elif path.path == "/zones":
                    value = zones()
                elif path.path == "/distribution":
                    value = zone_summary(hours)
                elif path.path == "/zone":
                    value = analyze(uuid.UUID(args["id"][0]), hours)
                elif path.path == "/privacy":
                    value = privacy(hours)
                else:
                    return self.reply(404, {})
            else:
                length = int(self.headers.get("Content-Length", "0"))
                if not 0 <= length <= 16384:
                    raise ValueError("Solicitud demasiado grande.")
                data = json.loads(self.rfile.read(length) or "{}")
                if path.path == "/rules":
                    with exp.lock:
                        if exp.active:
                            raise ValueError(
                                "Guarda las reglas cuando se cierre la prueba."
                            )
                        value = health_rules.save(data)
                elif path.path == "/cleanup":
                    if (
                        auth.json().get("subject")
                        != os.getenv("TBJ_CLEANUP_USER", "Superadmin")
                        or data.get("confirm") != "LIMPIAR"
                    ):
                        return self.reply(
                            403, {"error": "Se requiere confirmación de administrador."}
                        )
                    with exp.lock:
                        if exp.active:
                            raise ValueError("Hay una prueba activa.")
                        value = operations.cleanup(data["expected"])
                elif path.path == "/start":
                    for k in ("resource", "lag", "latency"):
                        n = data.get("thresholds", {}).get(k, 1)
                        if type(n) != int or not 1 <= n <= (
                            100 if k == "resource" else 1000000
                        ):
                            label = {
                                "resource": "Consumo de recursos",
                                "lag": "Eventos pendientes",
                                "latency": "Demora p95 (ms)",
                            }[k]
                            limit = "100" if k == "resource" else "1.000.000"
                            raise ValueError(
                                f"{label}: escribe un entero entre 1 y {limit}."
                            )
                    value = exp.start(data, token)
                elif path.path == "/stop":
                    with exp.lock:
                        if data.get("id") != exp.active or not exp.active:
                            raise ValueError("La ejecución seleccionada ya terminó.")
                        exp.stop.set()
                    value = True
                elif path.path == "/configure":
                    with exp.lock:
                        if exp.active:
                            raise ValueError("Espera al cierre de la ejecución.")
                        value = resources.configure(
                            data["service"], data["cpu"], data["ram"], data["replicas"]
                        )
                elif path.path == "/zones":
                    value = save_zone(
                        uuid.uuid4(),
                        data["name"],
                        data["coordinates"],
                        uuid.UUID(data["operation"]),
                        data.get("revision", 0),
                    )
                else:
                    return self.reply(404, {})
            self.reply(200, value)
        except (KeyError, TypeError, ValueError, psycopg.DataError) as exc:
            self.reply(400, {"error": str(exc)})
        except psycopg.Error:
            self.reply(
                503,
                {
                    "error": "PostGIS no pudo completar la operación. Comprueba la base y vuelve a consultar."
                },
            )
        except requests.RequestException:
            self.reply(
                503,
                {"error": "Servicio externo sin respuesta. Revisa Auth o Prometheus."},
            )
        except (
            RuntimeError,
            OSError,
            subprocess.SubprocessError,
        ) as exc:
            print("Laboratorio:", type(exc).__name__, flush=True)
            self.reply(
                503,
                {
                    "error": str(exc)
                    if isinstance(exc, RuntimeError)
                    else "Dependencia del laboratorio no disponible."
                },
            )

    def reply(self, status, value):
        body = json.dumps(value, default=encode).encode()
        self.send_response(status)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)

    do_GET = handle_request
    do_POST = handle_request


if __name__ == "__main__":
    server = ThreadingHTTPServer(("127.0.0.1", 7110), Api)
    health_rules.initialize()
    initialize()
    threading.Thread(target=health_rules.monitor, daemon=True).start()
    print("Controlador TBJ en 127.0.0.1:7110", flush=True)
    server.serve_forever()
