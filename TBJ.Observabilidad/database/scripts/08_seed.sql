INSERT INTO monitoring.alert_rules (code, warning_threshold, critical_threshold)
VALUES ('SPEED_THRESHOLD', 70, 100)
ON CONFLICT (code) DO UPDATE SET
    warning_threshold = EXCLUDED.warning_threshold,
    critical_threshold = EXCLUDED.critical_threshold,
    updated_at = now();

INSERT INTO simulation.runs
    (simulation_id, name, requested_count, concurrency, interval_ms, bounds, status, started_at, finished_at)
VALUES
    ('00000000-0000-0000-0000-000000000001', 'Seed demo', 2, 1, 0,
     '{"minLatitude":-0.25,"maxLatitude":-0.15,"minLongitude":-78.55,"maxLongitude":-78.45}'::jsonb,
     'completed', now() - interval '3 minutes', now() - interval '1 minute')
ON CONFLICT (simulation_id) DO NOTHING;

INSERT INTO telemetry.mobility_events
    (event_id, simulation_id, device_id, route_id, occurred_at, latitude, longitude, speed_kph, zone, source, payload)
VALUES
 ('00000000-0000-0000-0000-000000000011', '00000000-0000-0000-0000-000000000001', 'gps-demo-01', 'ruta-demo-centro', now() - interval '3 minutes', -0.2201, -78.5123, 32.5, 'Centro', 'seed', '{"source":"seed"}'),
 ('00000000-0000-0000-0000-000000000012', '00000000-0000-0000-0000-000000000001', 'gps-demo-02', 'ruta-demo-norte', now() - interval '1 minute', -0.1600, -78.4800, 78.0, 'Norte', 'seed', '{"source":"seed"}')
ON CONFLICT (event_id) DO NOTHING;

INSERT INTO monitoring.alerts
    (event_id, severity, code, message, zone, occurred_at)
VALUES
 ('00000000-0000-0000-0000-000000000012', 'warning', 'SPEED_THRESHOLD', 'Velocidad de ejemplo supera el umbral configurado.', 'Norte', now() - interval '1 minute')
ON CONFLICT (event_id, code) DO NOTHING;
