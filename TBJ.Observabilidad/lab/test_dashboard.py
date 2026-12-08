"""Regression checks. SQL targets temporary tables with no production data."""

import datetime
import unittest
import uuid
from base64 import b64decode
from contextlib import contextmanager
from io import BytesIO
from unittest.mock import patch

from openpyxl import load_workbook

import operations
import reports
from storage import database


class Dashboard(unittest.TestCase):
    def test_exports(self):
        data = []
        samples = []
        for i in (1, 2):
            item = {"elapsed": 10, "stored": 5 * i, "p95": 0, "usage": [], "alerts": []}
            data.append(
                {
                    "id": uuid.uuid4(),
                    "started": datetime.datetime.now(datetime.timezone.utc),
                    "profile": {"mode": "constant" if i == 1 else "stepped", "rate": 5},
                    "result": item,
                    "resources": [],
                    "state": "Completa",
                }
            )
            samples.append([item])
        report = reports.render(data, samples, "screen")
        self.assertEqual(
            next(row[3] for row in report["rows"] if row[0] == "Persistidos"), 100
        )
        self.assertIsNone(
            next(row[3] for row in report["rows"] if row[0].startswith("Latencia"))
        )
        book = load_workbook(
            BytesIO(b64decode(reports.render(data, samples, "xlsx")["file"]))
        )
        self.assertEqual(book["Muestras B"]["E2"].value, 10)
        self.assertEqual(len(book.sheetnames), 7)
        self.assertIn(
            b"%PDF", b64decode(reports.render(data, samples, "pdf")["file"])[:8]
        )

    def test_cleanup_and_overlaps(self):
        with database() as conn:
            conn.execute("""CREATE TEMP TABLE experiments(ended timestamptz, archived_at timestamptz);
                CREATE TEMP TABLE runs(status text);
                CREATE TEMP TABLE mobility_events(position geometry,occurred_at timestamptz,inserted_at timestamptz);
                CREATE TEMP TABLE alerts(n int); CREATE TEMP TABLE resource_state(n int); CREATE TEMP TABLE resource_notices(n int);
                CREATE TEMP TABLE zones(id uuid,boundary geometry);
                INSERT INTO pg_temp.experiments VALUES(now());
                INSERT INTO pg_temp.mobility_events VALUES(ST_SetSRID(ST_Point(1,1),4326),now(),now());
                INSERT INTO pg_temp.alerts VALUES(1);
                INSERT INTO pg_temp.zones VALUES(gen_random_uuid(),ST_MakeEnvelope(0,0,2,2,4326)),
                      (gen_random_uuid(),ST_MakeEnvelope(1,1,3,3,4326));""")

            class Temporary:
                def execute(self, sql, args=None):
                    for schema in ("lab.", "simulation.", "telemetry.", "monitoring."):
                        sql = sql.replace(schema, "pg_temp.")
                    return conn.execute(sql, args)

            @contextmanager
            def isolated():
                yield Temporary()

            with (
                patch.object(operations, "database", isolated),
                patch.object(operations.resources, "lag", return_value=(0, 1)),
            ):
                ids = [r["id"] for r in conn.execute("select id from pg_temp.zones")]
                self.assertEqual(operations.combined(ids, 24)["total"], 1)
                counts = operations.counts(Temporary())
                with self.assertRaises(ValueError):
                    operations.cleanup({})
                conn.execute("INSERT INTO pg_temp.runs VALUES('running')")
                with self.assertRaises(ValueError):
                    operations.cleanup(counts)
                conn.execute("UPDATE pg_temp.runs SET status='completed'")
                self.assertEqual(operations.counts(Temporary())["experiments"], 1)
                operations.cleanup(counts)
                self.assertEqual(
                    operations.counts(Temporary()),
                    {"experiments": 0, "events": 0, "alerts": 0, "latest": None},
                )
                self.assertEqual(
                    conn.execute(
                        "select count(*) n from pg_temp.experiments where archived_at is not null"
                    ).fetchone()["n"],
                    1,
                )
                self.assertEqual(
                    conn.execute("select count(*) n from pg_temp.zones").fetchone()[
                        "n"
                    ],
                    2,
                )
            conn.rollback()
