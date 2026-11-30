BEGIN;

DO $$
DECLARE
    t text := 'registry-test-' || txid_current()::text;
    actual text;
BEGIN
    -- Unknown identities have no admission.
    IF EXISTS (
        SELECT 1
        FROM streaming_governance.current_tenant_classification
        WHERE generation = 'v2' AND tenant_id = t
    ) THEN
        RAISE EXCEPTION 'Unknown identity unexpectedly admitted';
    END IF;

    RAISE NOTICE 'PASS: Unknown identity excluded';

    INSERT INTO streaming_governance.tenant_classification
        (generation, tenant_id, classification, decision_reason)
    VALUES ('v2', t, 'OPERATIONAL', 'Transactional test');

    SELECT classification INTO actual
    FROM streaming_governance.current_tenant_classification
    WHERE generation = 'v2' AND tenant_id = t;

    IF actual IS DISTINCT FROM 'OPERATIONAL' THEN
        RAISE EXCEPTION 'Explicit admission failed';
    END IF;

    RAISE NOTICE 'PASS: Explicit admission';

    INSERT INTO streaming_governance.tenant_classification
        (generation, tenant_id, classification, decision_reason)
    VALUES ('v2', t, 'REVOKED', 'Transactional test');

    SELECT classification INTO actual
    FROM streaming_governance.current_tenant_classification
    WHERE generation = 'v2' AND tenant_id = t;

    IF actual IS DISTINCT FROM 'REVOKED' THEN
        RAISE EXCEPTION 'Revocation failed';
    END IF;

    RAISE NOTICE 'PASS: Admission revocation';

    INSERT INTO streaming_governance.tenant_classification
        (generation, tenant_id, classification, decision_reason)
    VALUES ('v2', t, 'ACCEPTANCE', 'Transactional test');

    INSERT INTO streaming_governance.tenant_classification
        (generation, tenant_id, classification, decision_reason)
    VALUES ('v2', t, 'OPERATIONAL', 'Transactional test');

    SELECT classification INTO actual
    FROM streaming_governance.current_tenant_classification
    WHERE generation = 'v2' AND tenant_id = t;

    IF actual IS DISTINCT FROM 'ACCEPTANCE' THEN
        RAISE EXCEPTION 'Acceptance precedence failed';
    END IF;

    RAISE NOTICE 'PASS: Permanent acceptance precedence';

    BEGIN
        UPDATE streaming_governance.tenant_classification
        SET decision_reason = 'Forbidden modification'
        WHERE tenant_id = t;

        RAISE EXCEPTION 'UPDATE unexpectedly succeeded';
    EXCEPTION WHEN raise_exception THEN
        IF SQLERRM <>
            'Tenant classification history is append-only' THEN
            RAISE;
        END IF;
    END;

    RAISE NOTICE 'PASS: History update denied';

    BEGIN
        DELETE FROM streaming_governance.tenant_classification
        WHERE tenant_id = t;

        RAISE EXCEPTION 'DELETE unexpectedly succeeded';
    EXCEPTION WHEN raise_exception THEN
        IF SQLERRM <>
            'Tenant classification history is append-only' THEN
            RAISE;
        END IF;
    END;

    RAISE NOTICE 'PASS: History deletion denied';

    BEGIN
        TRUNCATE streaming_governance.tenant_classification;

        RAISE EXCEPTION 'TRUNCATE unexpectedly succeeded';
    EXCEPTION WHEN raise_exception THEN
        IF SQLERRM <>
            'Tenant classification history is append-only' THEN
            RAISE;
        END IF;
    END;

    RAISE NOTICE 'PASS: History truncation denied';

    BEGIN
        INSERT INTO streaming_governance.tenant_classification
            (generation, tenant_id, classification, decision_reason)
        VALUES ('v2', t, 'INVALID', 'Transactional test');

        RAISE EXCEPTION 'Invalid classification accepted';
    EXCEPTION WHEN check_violation THEN
        NULL;
    END;

    RAISE NOTICE 'PASS: Invalid classification rejected';

    BEGIN
        INSERT INTO streaming_governance.tenant_classification
            (generation, tenant_id, classification, decision_reason)
        VALUES ('v1', t, 'OPERATIONAL', 'Transactional test');

        RAISE EXCEPTION 'Invalid generation accepted';
    EXCEPTION WHEN check_violation THEN
        NULL;
    END;

    RAISE NOTICE 'PASS: Invalid generation rejected';
END;
$$;

ROLLBACK;

SELECT 'REGISTRY_ACCEPTANCE_PASSED' AS result;
