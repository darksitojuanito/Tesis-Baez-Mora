DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'tbj_migrator') THEN
        CREATE ROLE tbj_migrator NOLOGIN;
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'tbj_monitoreo_rw') THEN
        CREATE ROLE tbj_monitoreo_rw NOLOGIN;
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'tbj_generador_rw') THEN
        CREATE ROLE tbj_generador_rw NOLOGIN;
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'tbj_graficador_ro') THEN
        CREATE ROLE tbj_graficador_ro NOLOGIN;
    END IF;
END $$;
