package ai.nexusagent.events.streaming;

import java.sql.DriverManager;
import java.util.Objects;
import java.util.Properties;

final class PostgresAcceptanceRegistrar {

    private PostgresAcceptanceRegistrar() {}

    static void register(String tenant) throws Exception {

        var properties = new Properties();
        properties.setProperty(
                "user", "nexus_stream_acceptance_registrar");
        properties.setProperty(
                "password", Objects.requireNonNull(
                        System.getenv("NEXUS_REGISTRAR_DB_PASSWORD")));
        properties.setProperty("connectTimeout", "5");
        properties.setProperty("socketTimeout", "10");

        try (var connection = DriverManager.getConnection(
                Objects.requireNonNull(
                        System.getenv("NEXUS_REGISTRY_JDBC_URL")),
                properties)) {

            connection.setAutoCommit(false);

            try (var statement = connection.prepareStatement(
                    "SELECT streaming_governance.register_acceptance_tenant(?)")) {

                statement.setQueryTimeout(5);
                statement.setString(1, tenant);
                statement.execute();
                connection.commit();
            }
        }

        var classification =
                PostgresTenantAdmissionRegistry.readFromEnvironment(
                        StreamGeneration.PROSPECTIVE);

        if (!classification.acceptance().contains(tenant)
                || classification.operational().contains(tenant)) {
            throw new IllegalStateException(
                    "Durable acceptance registration not verified");
        }
    }
}
