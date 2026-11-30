BEGIN;

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_roles
        WHERE rolname = 'nexus_stream_registry_reader'
    ) THEN
        CREATE ROLE nexus_stream_registry_reader
            NOLOGIN NOSUPERUSER NOCREATEDB
            NOCREATEROLE NOREPLICATION NOBYPASSRLS;
    END IF;
END;
$$;

ALTER ROLE nexus_stream_registry_reader
    NOSUPERUSER NOCREATEDB NOCREATEROLE
    NOREPLICATION NOBYPASSRLS;

REVOKE ALL ON SCHEMA streaming_governance
FROM nexus_stream_registry_reader;

REVOKE ALL ON ALL TABLES IN SCHEMA streaming_governance
FROM nexus_stream_registry_reader;

GRANT USAGE ON SCHEMA streaming_governance
TO nexus_stream_registry_reader;

GRANT SELECT ON
    streaming_governance.current_tenant_classification
TO nexus_stream_registry_reader;

COMMIT;
