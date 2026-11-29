DO $$
BEGIN
    IF to_regclass('public.mobility_events') IS NOT NULL THEN
        INSERT INTO telemetry.mobility_events
            (event_id, device_id, route_id, occurred_at, latitude, longitude, speed_kph, zone, payload, inserted_at)
        SELECT event_id, device_id, route_id, occurred_at, latitude, longitude, speed_kph, zone, payload, inserted_at
        FROM public.mobility_events
        ON CONFLICT (event_id) DO NOTHING;
    END IF;

    IF to_regclass('public.monitoring_alerts') IS NOT NULL THEN
        INSERT INTO monitoring.alerts
            (alert_id, event_id, severity, code, message, zone, occurred_at, created_at)
        SELECT alert_id, event_id, severity, code, message, zone, occurred_at, created_at
        FROM public.monitoring_alerts
        ON CONFLICT (alert_id) DO NOTHING;
    END IF;
END $$;
