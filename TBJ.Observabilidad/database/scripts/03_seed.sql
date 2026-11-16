INSERT INTO mobility_events (device_id, route_id, occurred_at, latitude, longitude, speed_kph, zone, payload)
VALUES
 ('gps-demo-01', 'ruta-demo-centro', now() - interval '3 minutes', -0.2201, -78.5123, 32.5, 'Centro', '{"source":"seed"}'),
 ('gps-demo-02', 'ruta-demo-norte', now() - interval '1 minute', -0.1600, -78.4800, 78.0, 'Norte', '{"source":"seed"}')
ON CONFLICT DO NOTHING;

INSERT INTO monitoring_alerts (severity, code, message, zone, occurred_at)
SELECT 'warning', 'SPEED_THRESHOLD', 'Velocidad de ejemplo supera el umbral configurado.', 'Norte', now() - interval '1 minute'
WHERE NOT EXISTS (SELECT 1 FROM monitoring_alerts WHERE code = 'SPEED_THRESHOLD' AND message LIKE 'Velocidad de ejemplo%');
