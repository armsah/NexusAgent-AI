package ai.nexusagent.events.persistence;

import org.junit.jupiter.api.Test;

import java.util.Map;

import static org.junit.jupiter.api.Assertions.*;

class AgentArtifactTest {

    @Test
    void validArtifactPreservesIdentity() {
        var artifact = new AgentArtifact(
                "tenant-a", "artifact-a", "trace", "{}");

        assertEquals("tenant-a", artifact.tenantId());
        assertEquals("artifact-a", artifact.artifactId());
        assertEquals("trace", artifact.artifactType());
        assertEquals("{}", artifact.payload());
    }

    @Test
    void hashIsDeterministic() {
        var artifact = new AgentArtifact("t", "a", "trace", "abc");

        assertEquals(
                "ba7816bf8f01cfea414140de5dae2223"
                + "b00361a396177a9cb410ff61f20015ad",
                artifact.payloadSha256());
    }

    @Test
    void rejectsBlankTenant() {
        assertThrows(IllegalArgumentException.class,
                () -> new AgentArtifact(" ", "a", "trace", "{}"));
    }

    @Test
    void rejectsOversizedIdentity() {
        assertThrows(IllegalArgumentException.class,
                () -> new AgentArtifact(
                        "t", "a".repeat(129), "trace", "{}"));
    }

    @Test
    void rejectsControlCharacters() {
        assertThrows(IllegalArgumentException.class,
                () -> new AgentArtifact(
                        "t\n", "a", "trace", "{}"));
    }

    @Test
    void rejectsNonCanonicalIdentity() {
        assertThrows(IllegalArgumentException.class,
                () -> new AgentArtifact(
                        "t", " a", "trace", "{}"));
    }

    @Test
    void rejectsOversizedUtf8Payload() {
        assertThrows(IllegalArgumentException.class,
                () -> new AgentArtifact(
                        "t", "a", "trace",
                        "é".repeat(131073)));
    }

    @Test
    void rejectsBlankPayload() {
        assertThrows(IllegalArgumentException.class,
                () -> new AgentArtifact(
                        "t", "a", "trace", " "));
    }

    @Test
    void missingCredentialFailsClosed() {
        assertThrows(IllegalStateException.class,
                () -> MongoArtifactConnection.open(Map.of()));
    }

    @Test
    void invalidPortRejected() {
        assertThrows(IllegalArgumentException.class,
                () -> MongoArtifactConnection.open(Map.of(
                        "NEXUS_MONGO_PASSWORD", "test",
                        "NEXUS_MONGO_PORT", "65536")));
    }
}
