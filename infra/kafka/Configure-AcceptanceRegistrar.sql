BEGIN;

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_roles
        WHERE rolname = 'nexus_stream_acceptance_registrar'
    ) THEN
        CREATE ROLE nexus_stream_acceptance_registrar
            NOLOGIN NOSUPERUSER NOCREATEDB
            NOCREATEROLE NOREPLICATION NOBYPASSRLS;
    END IF;
END;
$$;

CREATE OR REPLACE FUNCTION
streaming_governance.register_acceptance_tenant(p_tenant text)
RETURNS void
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = pg_catalog, streaming_governance
AS $$
BEGIN
    INSERT INTO streaming_governance.tenant_classification
        (generation, tenant_id, classification, decision_reason)
    VALUES
        ('v2', p_tenant, 'ACCEPTANCE', 'Streaming recovery acceptance');
END;
$$;

REVOKE ALL ON FUNCTION
streaming_governance.register_acceptance_tenant(text)
FROM PUBLIC;

REVOKE ALL ON SCHEMA streaming_governance
FROM nexus_stream_acceptance_registrar;

REVOKE ALL ON ALL TABLES IN SCHEMA streaming_governance
FROM nexus_stream_acceptance_registrar;

GRANT USAGE ON SCHEMA streaming_governance
TO nexus_stream_acceptance_registrar;

GRANT EXECUTE ON FUNCTION
streaming_governance.register_acceptance_tenant(text)
TO nexus_stream_acceptance_registrar;

COMMIT;
