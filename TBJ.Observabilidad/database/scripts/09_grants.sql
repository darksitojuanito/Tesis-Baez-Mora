GRANT USAGE ON SCHEMA telemetry, monitoring TO tbj_monitoreo_rw;
GRANT SELECT, INSERT, UPDATE ON telemetry.mobility_events TO tbj_monitoreo_rw;
GRANT SELECT, INSERT, UPDATE ON monitoring.alerts, monitoring.alert_rules TO tbj_monitoreo_rw;
GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA telemetry, monitoring TO tbj_monitoreo_rw;

GRANT USAGE ON SCHEMA simulation TO tbj_generador_rw;
GRANT SELECT, INSERT, UPDATE ON simulation.runs TO tbj_generador_rw;

GRANT USAGE ON SCHEMA reporting TO tbj_graficador_ro;
GRANT SELECT ON reporting.v_latest_mobility_events, reporting.v_open_alerts TO tbj_graficador_ro;

GRANT USAGE ON SCHEMA infra TO tbj_migrator;
GRANT ALL ON infra.schema_version TO tbj_migrator;

INSERT INTO infra.schema_version(version)
VALUES (2)
ON CONFLICT (version) DO NOTHING;
