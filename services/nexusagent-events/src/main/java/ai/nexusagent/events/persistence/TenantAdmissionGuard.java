package ai.nexusagent.events.persistence;

import ai.nexusagent.events.streaming.PostgresTenantAdmissionRegistry;
import ai.nexusagent.events.streaming.StreamGeneration;

import java.sql.SQLException;
import java.util.Objects;

public final class TenantAdmissionGuard {

    @FunctionalInterface
    interface Authority {
        PostgresTenantAdmissionRegistry.Classification read()
                throws SQLException;
    }

    private final Authority authority;

    public TenantAdmissionGuard() {
        this(() -> PostgresTenantAdmissionRegistry.readFromEnvironment(
                StreamGeneration.PROSPECTIVE));
    }

    TenantAdmissionGuard(Authority authority) {
        this.authority = Objects.requireNonNull(authority);
    }

    public void requireOperational(String tenant) throws SQLException {
        AgentArtifact.validateIdentity(tenant, 256);

        var classification = authority.read();

        if (classification.acceptance().contains(tenant)
                || !classification.operational().contains(tenant)) {
            throw new SecurityException(
                    "Tenant is not admitted for operational persistence");
        }
    }
}
