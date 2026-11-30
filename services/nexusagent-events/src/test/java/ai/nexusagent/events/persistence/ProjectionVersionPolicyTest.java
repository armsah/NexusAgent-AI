package ai.nexusagent.events.persistence;

import com.fasterxml.jackson.databind.ObjectMapper;
import com.fasterxml.jackson.databind.node.ObjectNode;
import org.junit.jupiter.api.Test;

import static org.junit.jupiter.api.Assertions.*;

class ProjectionVersionPolicyTest {

    private ObjectNode snapshot(long count) {
        return new ObjectMapper().createObjectNode()
                .put("tenantId", "tenant")
                .put("schemaVersion", 1)
                .put("acceptedEvents", count);
    }

    @Test
    void newerSourceVersionAccepted() throws Exception {
        assertEquals(
                ProjectionVersionPolicy.Decision.ADVANCE,
                ProjectionVersionPolicy.evaluate(
                        snapshot(10), snapshot(11)));
    }

    @Test
    void olderSourceVersionRejected() {
        assertThrows(IllegalStateException.class,
                () -> ProjectionVersionPolicy.evaluate(
                        snapshot(11), snapshot(10)));
    }

    @Test
    void identicalReplayAccepted() throws Exception {
        assertEquals(
                ProjectionVersionPolicy.Decision.IDENTICAL_REPLAY,
                ProjectionVersionPolicy.evaluate(
                        snapshot(10), snapshot(10)));
    }

    @Test
    void equalVersionConflictRejected() {
        var incoming = snapshot(10).put("different", true);

        assertThrows(IllegalStateException.class,
                () -> ProjectionVersionPolicy.evaluate(
                        snapshot(10), incoming));
    }

    @Test
    void negativeVersionRejected() {
        assertThrows(IllegalArgumentException.class,
                () -> ProjectionVersionPolicy.version(snapshot(-1)));
    }

    @Test
    void missingVersionRejected() {
        var snapshot = snapshot(1);
        snapshot.remove("acceptedEvents");

        assertThrows(IllegalArgumentException.class,
                () -> ProjectionVersionPolicy.version(snapshot));
    }

    @Test
    void fractionalVersionRejected() {
        assertThrows(IllegalArgumentException.class,
                () -> ProjectionVersionPolicy.version(
                        snapshot(1).put("acceptedEvents", 1.5)));
    }

    @Test
    void textualVersionRejected() {
        assertThrows(IllegalArgumentException.class,
                () -> ProjectionVersionPolicy.version(
                        snapshot(1).put("acceptedEvents", "1")));
    }
}
