DO $$
BEGIN
    CREATE EXTENSION IF NOT EXISTS postgis;
EXCEPTION
    WHEN OTHERS THEN
        RAISE NOTICE 'PostGIS no está instalado en este servidor; se continuará sin columna espacial.';
END $$;
CREATE EXTENSION IF NOT EXISTS pgcrypto;
