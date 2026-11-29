CREATE OR REPLACE VIEW reporting.v_latest_mobility_events AS
SELECT event_id, simulation_id, device_id, route_id, occurred_at, latitude, longitude,
       speed_kph, zone, source, inserted_at, first_name, last_name, ip_address, device_type
FROM telemetry.mobility_events;

CREATE OR REPLACE VIEW reporting.v_open_alerts AS
SELECT alert_id, event_id, severity, code, message, zone, occurred_at, created_at
FROM monitoring.alerts
WHERE acknowledged_at IS NULL;
