package ai.nexusagent.events.persistence;

import ai.nexusagent.events.streaming.PostgresTenantAdmissionRegistry.Classification;
import org.junit.jupiter.api.Test;

import java.sql.SQLException;
import java.util.Set;
import java.util.concurrent.atomic.AtomicReference;

import static org.junit.jupiter.api.Assertions.*;

class TenantAdmissionGuardTest {

    @Test
    void explicitlyAdmittedTenantAllowed() throws Exception {
        new TenantAdmissionGuard(() ->
                new Classification(Set.of(), Set.of("t")))
                .requireOperational("t");
    }

    @Test
    void unknownTenantDenied() {
        var guard = new TenantAdmissionGuard(() ->
                new Classification(Set.of(), Set.of()));

        assertThrows(SecurityException.class,
                () -> guard.requireOperational("t"));
    }

    @Test
    void acceptanceOverridesAdmission() {
        var guard = new TenantAdmissionGuard(() ->
                new Classification(Set.of("t"), Set.of("t")));

        assertThrows(SecurityException.class,
                () -> guard.requireOperational("t"));
    }

    @Test
    void revocationObservedWithoutRestart() throws Exception {
        var state = new AtomicReference<>(
                new Classification(Set.of(), Set.of("t")));

        var guard = new TenantAdmissionGuard(state::get);
        guard.requireOperational("t");

        state.set(new Classification(Set.of(), Set.of()));

        assertThrows(SecurityException.class,
                () -> guard.requireOperational("t"));
    }

    @Test
    void unavailableAuthorityFailsClosed() {
        var guard = new TenantAdmissionGuard(() -> {
            throw new SQLException("Unavailable");
        });

        assertThrows(SQLException.class,
                () -> guard.requireOperational("t"));
    }

    @Test
    void invalidTenantDenied() {
        var guard = new TenantAdmissionGuard(() ->
                new Classification(Set.of(), Set.of()));

        assertThrows(IllegalArgumentException.class,
                () -> guard.requireOperational(" "));
    }
}
