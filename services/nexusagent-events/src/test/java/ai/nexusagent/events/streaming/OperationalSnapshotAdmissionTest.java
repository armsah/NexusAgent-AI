package ai.nexusagent.events.streaming;

import org.junit.jupiter.api.Test;

import java.util.Map;
import java.util.Set;

import static org.junit.jupiter.api.Assertions.*;

class OperationalSnapshotAdmissionTest {

    @Test
    void admitsOnlyExplicitOperationalIdentities() {

        var original = Map.of(
                "verified-operational", "snapshot-a",
                "registered-acceptance", "snapshot-b",
                "unverified-historical", "snapshot-c");

        assertEquals(
                Map.of("verified-operational", "snapshot-a"),
                OperationalSnapshotAdmission.select(
                        original,
                        Set.of("verified-operational"),
                        Set.of("registered-acceptance")));

        assertEquals(3, original.size());
    }

    @Test
    void acceptanceDispositionOverridesAdmission() {

        assertEquals(
                OperationalSnapshotAdmission.Disposition
                        .PRESERVED_REGISTERED_ACCEPTANCE,
                OperationalSnapshotAdmission.classify(
                        "tenant-a",
                        Set.of("tenant-a"),
                        Set.of("tenant-a")));
    }

    @Test
    void emptyAdmissionFailsClosed() {

        assertTrue(OperationalSnapshotAdmission.select(
                Map.of("unknown", "snapshot"),
                Set.of(),
                Set.of()).isEmpty());
    }

    @Test
    void tenantNamesDoNotEstablishProvenance() {

        assertEquals(
                OperationalSnapshotAdmission.Disposition
                        .PRESERVED_UNVERIFIED,
                OperationalSnapshotAdmission.classify(
                        "e738-operational-example",
                        Set.of(),
                        Set.of()));
    }

    @Test
    void unrelatedAdmittedIdentityRemainsVisible() {

        assertEquals(
                Map.of("tenant-a-other", "b"),
                OperationalSnapshotAdmission.select(
                        Map.of(
                                "tenant-a", "a",
                                "tenant-a-other", "b"),
                        Set.of("tenant-a-other"),
                        Set.of("tenant-a")));
    }
}
