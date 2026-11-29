CREATE INDEX IF NOT EXISTS ix_simulation_runs_created_at ON simulation.runs (created_at DESC);
CREATE INDEX IF NOT EXISTS ix_simulation_runs_status ON simulation.runs (status, created_at DESC);
CREATE INDEX IF NOT EXISTS ix_mobility_events_occurred_at ON telemetry.mobility_events (occurred_at DESC);
CREATE INDEX IF NOT EXISTS ix_mobility_events_device_time ON telemetry.mobility_events (device_id, occurred_at DESC);
CREATE INDEX IF NOT EXISTS ix_mobility_events_simulation_time ON telemetry.mobility_events (simulation_id, occurred_at DESC);
CREATE INDEX IF NOT EXISTS ix_mobility_events_zone ON telemetry.mobility_events (zone);
DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = 'telemetry' AND table_name = 'mobility_events' AND column_name = 'position') THEN
        EXECUTE 'CREATE INDEX IF NOT EXISTS ix_mobility_events_position_gist ON telemetry.mobility_events USING gist (position)';
    END IF;
END $$;
CREATE INDEX IF NOT EXISTS ix_monitoring_alerts_created_at ON monitoring.alerts (created_at DESC);
CREATE INDEX IF NOT EXISTS ix_monitoring_alerts_open ON monitoring.alerts (severity, created_at DESC) WHERE acknowledged_at IS NULL;
