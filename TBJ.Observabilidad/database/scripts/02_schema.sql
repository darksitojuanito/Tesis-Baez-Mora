CREATE TABLE IF NOT EXISTS mobility_events (
    event_id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    device_id varchar(120) NOT NULL,
    route_id varchar(120) NOT NULL,
    occurred_at timestamptz NOT NULL,
    latitude double precision NOT NULL CHECK (latitude BETWEEN -90 AND 90),
    longitude double precision NOT NULL CHECK (longitude BETWEEN -180 AND 180),
    speed_kph double precision NOT NULL CHECK (speed_kph >= 0),
    zone varchar(120) NOT NULL,
    position geography(Point, 4326) GENERATED ALWAYS AS
        (ST_SetSRID(ST_MakePoint(longitude, latitude), 4326)::geography) STORED,
    payload jsonb NOT NULL DEFAULT '{}'::jsonb,
    inserted_at timestamptz NOT NULL DEFAULT now()
);

CREATE INDEX IF NOT EXISTS ix_mobility_events_occurred_at ON mobility_events (occurred_at DESC);
CREATE INDEX IF NOT EXISTS ix_mobility_events_device_time ON mobility_events (device_id, occurred_at DESC);
CREATE INDEX IF NOT EXISTS ix_mobility_events_zone ON mobility_events (zone);
CREATE INDEX IF NOT EXISTS ix_mobility_events_position_gist ON mobility_events USING gist (position);

CREATE TABLE IF NOT EXISTS monitoring_alerts (
    alert_id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    event_id uuid REFERENCES mobility_events(event_id) ON DELETE SET NULL,
    severity varchar(20) NOT NULL CHECK (severity IN ('info', 'warning', 'critical')),
    code varchar(80) NOT NULL,
    message text NOT NULL,
    zone varchar(120),
    occurred_at timestamptz NOT NULL,
    acknowledged boolean NOT NULL DEFAULT false,
    created_at timestamptz NOT NULL DEFAULT now()
);

CREATE INDEX IF NOT EXISTS ix_monitoring_alerts_created_at ON monitoring_alerts (created_at DESC);
CREATE INDEX IF NOT EXISTS ix_monitoring_alerts_open ON monitoring_alerts (severity, created_at DESC) WHERE acknowledged = false;
