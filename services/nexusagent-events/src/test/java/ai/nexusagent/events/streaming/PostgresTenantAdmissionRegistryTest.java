package ai.nexusagent.events.streaming;

import org.junit.jupiter.api.Test;

import java.sql.DriverManager;
import java.sql.SQLException;

import static org.junit.jupiter.api.Assertions.*;

class PostgresTenantAdmissionRegistryTest {

    private static String environment(String name) {

        String value = System.getenv(name);

        assertNotNull(value, "Missing configuration: " + name);
        assertFalse(value.isBlank());

        return value;
    }

    @Test
    void readsAuthoritativeClassification() throws Exception {

        var result =
                PostgresTenantAdmissionRegistry.readFromEnvironment(
                        StreamGeneration.PROSPECTIVE);

        assertFalse(result.acceptance().isEmpty());

        for (String tenant : result.acceptance()) {
            assertFalse(result.operational().contains(tenant));
        }
    }

    @Test
    void rejectsLegacyGeneration() {

        assertThrows(IllegalArgumentException.class,
                () -> PostgresTenantAdmissionRegistry.read(
                        "jdbc:postgresql://127.0.0.1:15432/nexusagent",
                        "unused",
                        "unused",
                        StreamGeneration.LEGACY));
    }

    @Test
    void unavailableRegistryFailsClosed() {

        assertThrows(SQLException.class,
                () -> PostgresTenantAdmissionRegistry.read(
                        "jdbc:postgresql://127.0.0.1:1/nexusagent",
                        "unused",
                        "unused",
                        StreamGeneration.PROSPECTIVE));
    }

    @Test
    void readerCannotAccessUnderlyingHistory() throws Exception {

        try (var connection = DriverManager.getConnection(
                environment("NEXUS_REGISTRY_JDBC_URL"),
                environment("NEXUS_REGISTRY_DB_USER"),
                environment("NEXUS_REGISTRY_DB_PASSWORD"));
             var statement = connection.createStatement()) {

            statement.setQueryTimeout(5);

            SQLException failure = assertThrows(SQLException.class,
                    () -> statement.executeQuery("""
                            SELECT *
                            FROM streaming_governance.tenant_classification
                            """));

            assertEquals("42501", failure.getSQLState());
        }
    }

    @Test
    void readerCannotInsertClassification() throws Exception {

        try (var connection = DriverManager.getConnection(
                environment("NEXUS_REGISTRY_JDBC_URL"),
                environment("NEXUS_REGISTRY_DB_USER"),
                environment("NEXUS_REGISTRY_DB_PASSWORD"));
             var statement = connection.createStatement()) {

            connection.setAutoCommit(false);

            try {
                SQLException failure = assertThrows(SQLException.class,
                        () -> statement.executeUpdate("""
                                INSERT INTO
                                    streaming_governance.tenant_classification
                                    (generation, tenant_id,
                                     classification, decision_reason)
                                VALUES
                                    ('v2', 'unauthorized-reader-test',
                                     'OPERATIONAL', 'Must be denied')
                                """));

                assertEquals("42501", failure.getSQLState());
            }
            finally {
                connection.rollback();
            }
        }
    }

    @Test
    void authoritativeExportExcludesRegisteredAcceptance()
            throws Exception {

        var classification =
                PostgresTenantAdmissionRegistry.readFromEnvironment(
                        StreamGeneration.PROSPECTIVE);

        var snapshots = AuthoritativeTenantSnapshotExport.read(
                "localhost:19092",
                StreamGeneration.PROSPECTIVE);

        for (String tenant : classification.acceptance()) {
            assertFalse(snapshots.containsKey(tenant));
        }

        assertTrue(classification.operational()
                .containsAll(snapshots.keySet()));
    }
}
