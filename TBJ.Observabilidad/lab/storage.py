"""Durable laboratory data. All dates returned to CoreUI are UTC."""

import os
from contextlib import contextmanager

import psycopg
from psycopg.rows import dict_row


@contextmanager
def database():
    with psycopg.connect(
        os.getenv(
            "TBJ_LAB_DSN",
            "host=localhost port=5435 dbname=tbj_observabilidad user=tbj password=tbj_local_dev",
        ),
        connect_timeout=4,
        row_factory=dict_row,
    ) as conn:
        yield conn


def initialize():
    with database() as db:
        db.execute("""CREATE SCHEMA IF NOT EXISTS lab;
            CREATE TABLE IF NOT EXISTS lab.experiments(
                id uuid PRIMARY KEY, started timestamptz DEFAULT now(), ended timestamptz,
                state text NOT NULL, profile jsonb NOT NULL, resources jsonb NOT NULL,
                result jsonb NOT NULL DEFAULT '{}');
            ALTER TABLE lab.experiments ADD COLUMN IF NOT EXISTS archived_at timestamptz;
            CREATE TABLE IF NOT EXISTS lab.samples(
                id uuid REFERENCES lab.experiments, at timestamptz DEFAULT now(), sample jsonb NOT NULL);
            CREATE INDEX IF NOT EXISTS ix_lab_samples ON lab.samples(id,at);
            CREATE TABLE IF NOT EXISTS lab.zones(id uuid PRIMARY KEY, name text NOT NULL UNIQUE,
                boundary geometry(Polygon,4326) NOT NULL);""")
        db.execute(
            "UPDATE lab.experiments SET ended=now(), state='Interrumpida' WHERE ended IS NULL"
        )


def delivery(run):
    with database() as db:
        return db.execute(
            """SELECT count(*) stored,
            round(percentile_cont(.95) within group(order by extract(epoch from
            (e.inserted_at-(e.payload->>'ReceivedAt')::timestamptz))*1000))::bigint p95,
            coalesce(sum(octet_length(e.payload::text)),0)::bigint stored_bytes
            FROM telemetry.mobility_events e JOIN simulation.runs r USING(simulation_id)
            WHERE r.name=%s""",
            ("lab-" + run,),
        ).fetchone()


def zones():
    with database() as db:
        return db.execute(
            "SELECT id,name,revision,ST_AsGeoJSON(boundary)::json boundary FROM lab.zones ORDER BY name"
        ).fetchall()


def zone_summary(hours):
    with database() as db:
        return db.execute(
            """SELECT z.name,count(e.event_id) captures,avg(e.speed_kph) speed
            FROM lab.zones z LEFT JOIN telemetry.mobility_events e
            ON e.occurred_at BETWEEN now()-(%s * interval '1 hour') AND now()
            AND ST_Covers(z.boundary,e.position::geometry)
            GROUP BY z.id,z.name ORDER BY z.name""",
            (hours,),
        ).fetchall()


def save_zone(identifier, name, coords, operation, revision):
    import json

    if not name.strip() or len(name) > 80 or not 3 <= len(coords) <= 128:
        raise ValueError("Indica un nombre y entre 3 y 128 vértices.")
    if any(
        len(v) != 2 or not -180 <= v[0] <= 180 or not -90 <= v[1] <= 90 for v in coords
    ):
        raise ValueError("Coordenadas inválidas.")
    polygon = json.dumps({"type": "Polygon", "coordinates": [coords + [coords[0]]]})
    with database() as db:
        db.execute("SELECT pg_advisory_xact_lock(hashtext(%s))", (name.strip(),))
        existing = db.execute(
            "SELECT zone_id id,revision FROM lab.zone_operations WHERE operation=%s",
            (operation,),
        ).fetchone()
        if existing:
            return existing
        current = db.execute(
            "SELECT revision FROM lab.zones WHERE name=%s", (name.strip(),)
        ).fetchone()
        if revision != (current["revision"] if current else 0):
            raise ValueError("La zona cambió. Actualiza y confirma la versión vigente.")
        result = db.execute(
            """WITH p AS (SELECT ST_SetSRID(ST_GeomFromGeoJSON(%s),4326) AS g)
           INSERT INTO lab.zones(id,name,boundary) SELECT %s,%s,g FROM p WHERE ST_IsValid(g) AND ST_Area(g)>0
           ON CONFLICT(name) DO UPDATE SET boundary=excluded.boundary,revision=lab.zones.revision+1 RETURNING id,revision""",
            (polygon, identifier, name.strip()),
        ).fetchone()
        if not result:
            raise ValueError("El polígono se cruza o tiene área cero.")
        db.execute(
            "INSERT INTO lab.zone_operations VALUES(%s,%s,%s)",
            (operation, result["id"], result["revision"]),
        )
        return result


def analyze(zone, hours):
    with database() as db:
        rows = db.execute(
            """WITH points AS (
            SELECT e.event_id,e.position::geometry AS geom,e.speed_kph FROM telemetry.mobility_events e
            JOIN lab.zones z ON ST_Covers(z.boundary,e.position::geometry)
            WHERE z.id=%s AND occurred_at BETWEEN now()-(%s * interval '1 hour') AND now()
        ), center AS (SELECT ST_GeometricMedian(ST_Collect(geom)) c FROM points),
        distances AS (SELECT p.*,ST_Distance(geom::geography,c::geography) d FROM points p CROSS JOIN center),
        quartiles AS (SELECT percentile_cont(.25) within group(order by d) q1,
            percentile_cont(.75) within group(order by d) q3 FROM distances),
        labeled AS (SELECT *, q3+1.5*(q3-q1) threshold FROM distances CROSS JOIN quartiles)
        SELECT count(*) total, avg(speed_kph) speed, max(threshold) threshold,
        count(*) FILTER(WHERE d>threshold) atypical,
        (SELECT json_agg(t) FROM (SELECT ST_X(geom) lon,ST_Y(geom) lat,d distance,d>threshold far
            FROM labeled ORDER BY d DESC,event_id LIMIT 500) t) points FROM labeled""",
            (zone, hours),
        ).fetchone()
        return rows


def privacy(hours):
    with database() as db:
        return db.execute(
            """SELECT field, count(*) FILTER(WHERE value IS NULL) absent,
            count(*) FILTER(WHERE value IS NOT NULL AND protected=true) hashed,
            count(*) FILTER(WHERE value IS NOT NULL AND protected=false) clear,
            count(*) FILTER(WHERE value IS NOT NULL AND protected IS NULL) unknown
            FROM telemetry.mobility_events CROSS JOIN LATERAL (VALUES
            ('Nombre',first_name,(payload->>'NameProtected')::boolean),
            ('Apellido',last_name,(payload->>'NameProtected')::boolean),
            ('IP',ip_address,(payload->>'IpProtected')::boolean)) f(field,value,protected)
            WHERE inserted_at >= now()-(%s * interval '1 hour') GROUP BY field ORDER BY field""",
            (hours,),
        ).fetchall()
