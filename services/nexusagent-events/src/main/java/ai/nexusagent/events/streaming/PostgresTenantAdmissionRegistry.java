package ai.nexusagent.events.streaming;

import java.sql.DriverManager;
import java.sql.SQLException;
import java.util.HashSet;
import java.util.Map;
import java.util.Objects;
import java.util.Set;

public final class PostgresTenantAdmissionRegistry {

    private PostgresTenantAdmissionRegistry() {
    }

    public record Classification(
            Set<String> acceptance,
            Set<String> operational) {

        public Classification {
            acceptance = Set.copyOf(acceptance);
            operational = Set.copyOf(operational);
        }
    }

    public static Classification readFromEnvironment(
            StreamGeneration generation) throws SQLException {

        Map<String, String> environment = System.getenv();

        return read(
                required(environment, "NEXUS_REGISTRY_JDBC_URL"),
                required(environment, "NEXUS_REGISTRY_DB_USER"),
                required(environment, "NEXUS_REGISTRY_DB_PASSWORD"),
                generation);
    }

    private static String required(
            Map<String, String> environment,
            String name) {

        String value = environment.get(name);

        if (value == null || value.isBlank()) {
            throw new IllegalStateException(
                    "Missing registry configuration: " + name);
        }

        return value;
    }

    public static Classification read(
            String jdbcUrl,
            String username,
            String password,
            StreamGeneration generation) throws SQLException {

        Objects.requireNonNull(generation);

        if (generation != StreamGeneration.PROSPECTIVE) {
            throw new IllegalArgumentException(
                    "Registry supports prospective generation only");
        }

        Set<String> acceptance = new HashSet<>();
        Set<String> operational = new HashSet<>();

        String sql = """
                SELECT tenant_id, classification
                FROM streaming_governance.current_tenant_classification
                WHERE generation = ?
                """;

        java.util.Properties properties = new java.util.Properties();
        properties.setProperty("user", username);
        properties.setProperty("password", password);
        properties.setProperty("connectTimeout", "5");
        properties.setProperty("socketTimeout", "10");

        try (var connection =
                     DriverManager.getConnection(jdbcUrl, properties)) {

            connection.setReadOnly(true);

            try (var statement = connection.prepareStatement(sql)) {

                statement.setQueryTimeout(5);
                statement.setString(1, "v2");

                try (var rows = statement.executeQuery()) {

                    while (rows.next()) {

                        String tenant = rows.getString(1);
                        String classification = rows.getString(2);

                        if (tenant == null || tenant.isBlank()
                                || tenant.length() > 256
                                || !tenant.equals(tenant.strip())
                                || tenant.codePoints()
                                    .anyMatch(Character::isISOControl)) {
                            throw new SQLException(
                                    "Invalid registry tenant identity");
                        }

                        if (classification == null) {
                            throw new SQLException(
                                    "Missing registry classification");
                        }

                        switch (classification) {
                            case "ACCEPTANCE" -> acceptance.add(tenant);
                            case "OPERATIONAL" -> operational.add(tenant);
                            case "REVOKED" -> { }
                            default -> throw new SQLException(
                                    "Unknown registry classification");
                        }
                    }
                }
            }
        }

        operational.removeAll(acceptance);

        return new Classification(acceptance, operational);
    }
}
