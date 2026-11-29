CREATE TABLE IF NOT EXISTS simulation.runs (
    simulation_id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    name varchar(160) NOT NULL,
    requested_count integer NOT NULL CHECK (requested_count > 0),
    concurrency integer NOT NULL CHECK (concurrency > 0),
    interval_ms integer NOT NULL CHECK (interval_ms >= 0),
    bounds jsonb NOT NULL,
    status varchar(20) NOT NULL CHECK (status IN ('pending', 'running', 'completed', 'failed', 'cancelled')),
    started_at timestamptz,
    finished_at timestamptz,
    error_message text,
    created_at timestamptz NOT NULL DEFAULT now()
);

CREATE TABLE IF NOT EXISTS telemetry.mobility_events (
    event_id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    simulation_id uuid REFERENCES simulation.runs(simulation_id) ON DELETE SET NULL,
    device_id varchar(120) NOT NULL,
    route_id varchar(120) NOT NULL,
    occurred_at timestamptz NOT NULL,
    latitude double precision NOT NULL CHECK (latitude BETWEEN -90 AND 90),
    longitude double precision NOT NULL CHECK (longitude BETWEEN -180 AND 180),
    speed_kph double precision NOT NULL CHECK (speed_kph >= 0),
    zone varchar(120) NOT NULL,
    first_name varchar(128),
    last_name varchar(128),
    ip_address varchar(128),
    device_type varchar(40),
    source varchar(40) NOT NULL DEFAULT 'generator',
    payload jsonb NOT NULL DEFAULT '{}'::jsonb,
    inserted_at timestamptz NOT NULL DEFAULT now()
);

DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM pg_type WHERE typname = 'geography')
       AND NOT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = 'telemetry' AND table_name = 'mobility_events' AND column_name = 'position') THEN
        EXECUTE 'ALTER TABLE telemetry.mobility_events ADD COLUMN position geography(Point,4326) GENERATED ALWAYS AS (ST_SetSRID(ST_MakePoint(longitude, latitude), 4326)::geography) STORED';
    END IF;
END $$;

ALTER TABLE telemetry.mobility_events ADD COLUMN IF NOT EXISTS first_name varchar(128);
ALTER TABLE telemetry.mobility_events ADD COLUMN IF NOT EXISTS last_name varchar(128);
ALTER TABLE telemetry.mobility_events ADD COLUMN IF NOT EXISTS ip_address varchar(128);
ALTER TABLE telemetry.mobility_events ADD COLUMN IF NOT EXISTS device_type varchar(40);
ALTER TABLE telemetry.mobility_events ALTER COLUMN device_type DROP NOT NULL;

CREATE TABLE IF NOT EXISTS monitoring.alert_rules (
    code varchar(80) PRIMARY KEY,
    warning_threshold double precision,
    critical_threshold double precision,
    enabled boolean NOT NULL DEFAULT true,
    updated_at timestamptz NOT NULL DEFAULT now(),
    CHECK (warning_threshold IS NULL OR warning_threshold >= 0),
    CHECK (critical_threshold IS NULL OR critical_threshold >= 0)
);

CREATE TABLE IF NOT EXISTS monitoring.alerts (
    alert_id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    event_id uuid REFERENCES telemetry.mobility_events(event_id) ON DELETE SET NULL,
    severity varchar(20) NOT NULL CHECK (severity IN ('info', 'warning', 'critical')),
    code varchar(80) NOT NULL,
    message text NOT NULL,
    zone varchar(120),
    occurred_at timestamptz NOT NULL,
    acknowledged_at timestamptz,
    acknowledged_by varchar(120),
    created_at timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT uq_monitoring_alert_event_rule UNIQUE (event_id, code)
);
