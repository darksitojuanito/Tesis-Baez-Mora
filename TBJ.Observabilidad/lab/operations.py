"""Read-only summaries and guarded maintenance for the shared telemetry database."""

import resources
from storage import database


def notices():
    with database() as db:
        return db.execute("""WITH history AS (
          SELECT id::text key, started at_time, 'Experimento iniciado' message FROM lab.experiments
          UNION ALL SELECT id::text || '-end', ended, 'Experimento finalizado · ' || state FROM lab.experiments
          UNION ALL SELECT simulation_id::text, started_at, 'Simulación iniciada' FROM simulation.runs
            WHERE name NOT LIKE 'lab-%'
          UNION ALL SELECT simulation_id::text || '-end', finished_at, 'Simulación finalizada · ' ||
            CASE status WHEN 'completed' THEN 'completada' WHEN 'failed' THEN 'error' ELSE 'cancelada' END
            FROM simulation.runs WHERE name NOT LIKE 'lab-%'
          UNION ALL SELECT 'privacy-' || date_trunc('minute',inserted_at)::text, max(inserted_at),
            count(*) || ' eventos con nombre, apellido o IP sin hash'
            FROM telemetry.mobility_events WHERE inserted_at > now()-interval '24 hours'
            AND (((first_name IS NOT NULL OR last_name IS NOT NULL) AND payload->>'NameProtected'='false')
              OR (ip_address IS NOT NULL AND payload->>'IpProtected'='false'))
            GROUP BY date_trunc('minute',inserted_at))
          SELECT * FROM (SELECT *,NULL::text AS level,NULL::text AS service FROM history WHERE at_time IS NOT NULL
          UNION ALL SELECT id::text,stamp,mode || ' · ' || message,level,service FROM lab.resource_notices) n ORDER BY at_time DESC LIMIT 30""").fetchall()


def combined(ids, hours):
    with database() as db:
        return db.execute(
            """SELECT count(*) total FROM telemetry.mobility_events e
          WHERE occurred_at BETWEEN now()-(%s * interval '1 hour') AND now()
          AND EXISTS (SELECT 1 FROM lab.zones z WHERE z.id=ANY(%s)
                      AND ST_Covers(z.boundary,e.position::geometry))""",
            (hours, ids),
        ).fetchone()


def counts(db):
    return db.execute("""SELECT (SELECT count(*) FROM telemetry.mobility_events) events,
        (SELECT count(*) FROM lab.experiments WHERE ended IS NOT NULL AND archived_at IS NULL) experiments,
        ((SELECT count(*) FROM monitoring.alerts)+(SELECT count(*) FROM lab.resource_notices)) alerts,
        (SELECT max(inserted_at)::text FROM telemetry.mobility_events) latest""").fetchone()


def cleanup(expected):
    if resources.lag()[0] != 0:
        raise ValueError("Kafka tiene pendientes o no se pudo confirmar la entrega.")
    with database() as db:
        db.execute("SET LOCAL lock_timeout='3s'")
        db.execute("""LOCK TABLE lab.experiments, simulation.runs, telemetry.mobility_events,
                   monitoring.alerts,lab.resource_notices,lab.resource_state IN SHARE ROW EXCLUSIVE MODE""")
        if db.execute("""SELECT EXISTS(SELECT FROM lab.experiments WHERE ended IS NULL)
            OR EXISTS(SELECT FROM simulation.runs WHERE status IN ('pending','running')) busy""").fetchone()[
            "busy"
        ]:
            raise ValueError("Espera a que terminen las simulaciones.")
        current = counts(db)
        if current != expected:
            raise ValueError("Los datos cambiaron. Revisa de nuevo los totales.")
        db.execute("UPDATE lab.experiments SET archived_at=now() WHERE ended IS NOT NULL AND archived_at IS NULL")
        db.execute("DELETE FROM lab.resource_notices")
        db.execute("DELETE FROM lab.resource_state")
        db.execute("DELETE FROM monitoring.alerts")
        db.execute("DELETE FROM telemetry.mobility_events")
        return current
