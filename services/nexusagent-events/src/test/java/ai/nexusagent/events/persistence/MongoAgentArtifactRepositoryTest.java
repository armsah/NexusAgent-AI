package ai.nexusagent.events.persistence;

import com.mongodb.MongoCommandException;
import com.mongodb.MongoSecurityException;
import com.mongodb.client.MongoClient;
import org.bson.Document;
import org.junit.jupiter.api.*;

import java.util.HashMap;
import java.util.concurrent.Executors;
import java.util.concurrent.TimeUnit;

import static com.mongodb.client.model.Filters.eq;
import static org.junit.jupiter.api.Assertions.*;

class MongoAgentArtifactRepositoryTest {

    private static MongoClient client;
    private static MongoAgentArtifactRepository repository;
    private static String tenant;

    @BeforeAll
    static void connect() {
        tenant = System.getenv("NEXUS_MONGO_ACCEPTANCE_TENANT");

        assertNotNull(tenant, "Acceptance tenant required");
        assertTrue(tenant.matches("e81-acceptance-[a-f0-9]{32}"));

        client = MongoArtifactConnection.open();
        repository = new MongoAgentArtifactRepository(
                client.getDatabase(MongoArtifactConnection.DATABASE));
    }

    @AfterAll
    static void close() {
        if (client != null) {
            client.close();
        }
    }

    private AgentArtifact artifact(String id, String payload) {
        return new AgentArtifact(tenant, id, "acceptance", payload);
    }

    @Test
    void insertAndReadExactArtifact() {
        var artifact = artifact("read", "{\"result\":\"ok\"}");

        assertEquals(
                MongoAgentArtifactRepository.WriteResult.INSERTED,
                repository.store(artifact));

        assertEquals(artifact,
                repository.find(tenant, "read").orElseThrow());
    }

    @Test
    void identicalReplayIsIdempotent() {
        var artifact = artifact("replay", "{}");

        repository.store(artifact);

        assertEquals(
                MongoAgentArtifactRepository.WriteResult.ALREADY_PRESENT,
                repository.store(artifact));
    }

    @Test
    void conflictingPayloadRejected() {
        repository.store(artifact("conflict", "{\"version\":1}"));

        assertThrows(IllegalStateException.class,
                () -> repository.store(
                        artifact("conflict", "{\"version\":2}")));

        assertEquals("{\"version\":1}",
                repository.find(tenant, "conflict")
                        .orElseThrow().payload());
    }

    @Test
    void conflictingTypeRejected() {
        repository.store(artifact("type", "{}"));

        assertThrows(IllegalStateException.class,
                () -> repository.store(new AgentArtifact(
                        tenant, "type", "other", "{}")));
    }

    @Test
    void tenantScopeIsolated() {
        repository.store(artifact("isolated", "{}"));

        assertTrue(repository.find(
                tenant + "-other", "isolated").isEmpty());
    }

    @Test
    void unknownArtifactReturnsEmpty() {
        assertTrue(repository.find(
                tenant, "unknown").isEmpty());
    }

    @Test
    void survivesClientReconnect() {
        var artifact = artifact("reconnect", "{}");
        repository.store(artifact);

        try (var second = MongoArtifactConnection.open()) {
            var restored = new MongoAgentArtifactRepository(
                    second.getDatabase(
                            MongoArtifactConnection.DATABASE));

            assertEquals(artifact,
                    restored.find(tenant, "reconnect").orElseThrow());
        }
    }

    @Test
    void concurrentReplayProducesOneInsert() throws Exception {
        var artifact = artifact("concurrent", "{}");

        try (var pool = Executors.newFixedThreadPool(8)) {
            var futures = new java.util.ArrayList<
                    java.util.concurrent.Future<
                            MongoAgentArtifactRepository.WriteResult>>();

            for (int i = 0; i < 16; i++) {
                futures.add(pool.submit(
                        () -> repository.store(artifact)));
            }

            int inserted = 0;

            for (var future : futures) {
                if (future.get(20, TimeUnit.SECONDS)
                        == MongoAgentArtifactRepository
                            .WriteResult.INSERTED) {
                    inserted++;
                }
            }

            assertEquals(1, inserted);
        }
    }

    @Test
    void applicationDeletionDenied() {
        var collection = client.getDatabase(
                MongoArtifactConnection.DATABASE)
                .getCollection("agent_artifacts");

        var exception = assertThrows(MongoCommandException.class,
                () -> collection.deleteMany(eq("tenantId", tenant)));

        assertEquals(13, exception.getErrorCode());
    }

    @Test
    void wrongPasswordRejected() {
        var environment = new HashMap<>(System.getenv());
        environment.put("NEXUS_MONGO_PASSWORD",
                "deliberately-invalid-password");

        try (var invalid = MongoArtifactConnection.open(environment)) {
            assertThrows(MongoSecurityException.class,
                    () -> invalid.getDatabase(
                            MongoArtifactConnection.DATABASE)
                            .runCommand(new Document("ping", 1)));
        }
    }
}
