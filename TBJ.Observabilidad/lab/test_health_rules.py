import unittest
from contextlib import contextmanager
from unittest.mock import patch
from uuid import uuid4

import health_rules as hr
import storage


class AlertTests(unittest.TestCase):
    def setUp(self):
        self.rules = {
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
            for s in hr.resources.SERVICES
        }

    def test_transitions(self):
        for mode in ("visual", "docker"):
            previous = {}
            events = []
            for cpu in (
                0.1,
                0.8,
                0.8,
                0.8,
                0.96,
                0.96,
                0.96,
                None,
                0.87,
                0.87,
                0.8,
                0.8,
                0.1,
                0.1,
            ):
                rows = (
                    []
                    if cpu is None
                    else [
                        {
                            "instance": "one",
                            "service": "auth-api",
                            "cpu": 2 if mode == "docker" else 0,
                            "ram": 0,
                            "cpuUsed": cpu * (2 if mode == "docker" else 1),
                            "ramUsed": 0,
                        }
                    ]
                )
                previous, changes = hr.evaluate(rows, {"rules": self.rules}, previous)
                events.extend(e[1] for e in changes)
            self.assertEqual(events, ["warning", "critical", "warning", "normal"])

    def test_absolute_and_mixed(self):
        self.rules["coreui"]["ram"].update(unit="absolute", warning=300, critical=450)
        hr.validate(self.rules)
        rows = [
            {
                "instance": "PID 1",
                "service": "coreui",
                "cpu": 0,
                "ram": 0,
                "cpuUsed": 0.8,
                "ramUsed": 460,
            }
        ]
        previous, _ = hr.evaluate(rows, {"rules": self.rules}, {})
        _, events = hr.evaluate(rows, {"rules": self.rules}, previous)
        self.assertEqual(rows[0]["level"], "critical")
        self.assertEqual(len(events), 2)
        self.rules["coreui"]["ram"]["warning"] = 450
        with self.assertRaises(ValueError):
            hr.validate(self.rules)

    def test_zone_retry_transaction(self):
        # Temporary geometry and operation tables only. The connection always rolls back.
        with storage.database() as db:
            db.execute("""CREATE TEMP TABLE zones(id uuid primary key,name text unique,
                    boundary geometry(Polygon,4326), revision bigint default 1);
                    CREATE TEMP TABLE zone_operations(operation uuid primary key, zone_id uuid,revision bigint);""")

            class Temp:
                def execute(self, sql, params):
                    return db.execute(sql.replace("lab.", "pg_temp."), params)

            @contextmanager
            def temporary():
                yield Temp()

            with patch.object(storage, "database", temporary):
                op = uuid4()

                def save(op, rev):
                    return storage.save_zone(
                        uuid4(), "Centro", [[0, 0], [0, 1], [1, 1]], op, rev
                    )

                one = save(op, 0)
                self.assertEqual(one, save(op, 0))
                with self.assertRaises(ValueError):
                    save(uuid4(), 0)
                self.assertEqual(save(uuid4(), 1)["revision"], 2)
            db.rollback()
