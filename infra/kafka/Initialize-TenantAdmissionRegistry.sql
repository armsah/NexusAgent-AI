BEGIN;

CREATE SCHEMA IF NOT EXISTS streaming_governance;

CREATE TABLE IF NOT EXISTS streaming_governance.tenant_classification (
    generation varchar(16) NOT NULL
        CHECK (generation = 'v2'),

    tenant_id varchar(256) NOT NULL
        CHECK (
            length(tenant_id) > 0
            AND tenant_id = btrim(tenant_id)
            AND tenant_id !~ '[[:cntrl:]]'
        ),

    classification varchar(32) NOT NULL
        CHECK (classification IN (
            'ACCEPTANCE',
            'OPERATIONAL',
            'REVOKED'
        )),

    decision_id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,

    decision_reason text NOT NULL
        CHECK (length(btrim(decision_reason)) > 0),

    recorded_by text NOT NULL DEFAULT session_user,

    recorded_at timestamptz NOT NULL DEFAULT clock_timestamp()
);

CREATE INDEX IF NOT EXISTS ix_tenant_classification_lookup
ON streaming_governance.tenant_classification
    (generation, tenant_id, decision_id DESC);

CREATE OR REPLACE FUNCTION
    streaming_governance.protect_classification_history()
RETURNS trigger
LANGUAGE plpgsql
AS $$
BEGIN
    RAISE EXCEPTION
        'Tenant classification history is append-only';
END;
$$;

DROP TRIGGER IF EXISTS protect_classification_history
ON streaming_governance.tenant_classification;

CREATE TRIGGER protect_classification_history
BEFORE UPDATE OR DELETE OR TRUNCATE
ON streaming_governance.tenant_classification
FOR EACH STATEMENT
EXECUTE FUNCTION
    streaming_governance.protect_classification_history();

CREATE OR REPLACE VIEW
    streaming_governance.current_tenant_classification
AS
WITH latest AS (
    SELECT DISTINCT ON (generation, tenant_id)
        generation,
        tenant_id,
        classification,
        decision_id
    FROM streaming_governance.tenant_classification
    ORDER BY generation, tenant_id, decision_id DESC
),
acceptance AS (
    SELECT DISTINCT generation, tenant_id
    FROM streaming_governance.tenant_classification
    WHERE classification = 'ACCEPTANCE'
)
SELECT
    l.generation,
    l.tenant_id,
    CASE
        WHEN a.tenant_id IS NOT NULL THEN 'ACCEPTANCE'
        ELSE l.classification
    END AS classification
FROM latest l
LEFT JOIN acceptance a
    ON a.generation = l.generation
    AND a.tenant_id = l.tenant_id;

REVOKE ALL ON SCHEMA streaming_governance FROM PUBLIC;

REVOKE ALL ON ALL TABLES
IN SCHEMA streaming_governance FROM PUBLIC;

COMMIT;
