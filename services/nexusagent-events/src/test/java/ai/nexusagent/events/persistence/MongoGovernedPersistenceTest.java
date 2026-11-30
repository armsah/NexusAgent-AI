package ai.nexusagent.events.persistence;

import ai.nexusagent.events.streaming.PostgresTenantAdmissionRegistry.Classification;
import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import com.mongodb.MongoCommandException;
import com.mongodb.client.MongoClient;
import com.mongodb.client.MongoDatabase;
import org.junit.jupiter.api.*;

import java.util.Map;
import java.util.Set;
import java.util.concurrent.atomic.AtomicReference;

import static com.mongodb.client.model.Filters.eq;
import static com.mongodb.client.model.Updates.set;
import static org.junit.jupiter.api.Assertions.*;

class MongoGovernedPersistenceTest {

    private static MongoClient client;
    private static MongoDatabase database;
    private static String tenant;

    private MongoTenantAnalyticsRepository repository;
    private AtomicReference<Classification> authority;
    private AtomicReference<Map<String, JsonNode>> source;
    private TenantAdmissionGuard guard;
    private GovernedAnalyticsProjection projection;

    @BeforeAll
    static void connect() {
        tenant = System.getenv("NEXUS_MONGO_ACCEPTANCE_TENANT");

        assertNotNull(tenant);
        assertTrue(tenant.matches("e81-acceptance-[a-f0-9]{32}"));

        client = MongoArtifactConnection.open();
        database = client.getDatabase(MongoArtifactConnection.DATABASE);
    }

    void resetProjectionFixture() {
        tenant = System.getenv("NEXUS_MONGO_ACCEPTANCE_TENANT")
                + "-" + java.util.UUID.randomUUID()
                    .toString().replace("-", "");
    }

    @AfterAll
    static void close() {
        if (client != null) {
            client.close();
        }
    }

    @BeforeEach
    void prepare() {
        resetProjectionFixture();
        repository = new MongoTenantAnalyticsRepository(database);

        authority = new AtomicReference<>(
                new Classification(Set.of(), Set.of(tenant)));

        source = new AtomicReference<>(Map.of());
        guard = new TenantAdmissionGuard(authority::get);

        projection = new GovernedAnalyticsProjection(
                repository, guard, source::get);
    }

    private JsonNode snapshot(int count) {
        return new ObjectMapper().createObjectNode()
                .put("tenantId", tenant)
                .put("schemaVersion", 1)
                .put("acceptedEvents", count);
    }

    private void publish(int count) {
        source.set(Map.of(tenant, snapshot(count)));
    }

    @Test
    void persistsAndReconcilesCurrentSnapshot() throws Exception {
        publish(10);
        assertEquals(1, projection.synchronize());
        assertEquals(snapshot(10),
                projection.find(tenant).orElseThrow());

        publish(11);

        assertThrows(IllegalStateException.class,
                () -> projection.find(tenant));

        projection.synchronize();

        assertEquals(snapshot(11),
                projection.find(tenant).orElseThrow());
    }

    @Test
    void replayRemainsSingleProjection() throws Exception {
        publish(20);

        projection.synchronize();
        projection.synchronize();

        assertEquals(1, database.getCollection("tenant_analytics")
                .countDocuments(eq("tenantId", tenant)));

        assertEquals(snapshot(20),
                projection.find(tenant).orElseThrow());
    }

    @Test
    void retainedSnapshotNotExposedAfterSourceRemoval() throws Exception {
        publish(30);
        projection.synchronize();

        source.set(Map.of());

        assertTrue(projection.find(tenant).isEmpty());
    }

    @Test
    void revocationDeniesReadAndSynchronization() throws Exception {
        publish(40);
        projection.synchronize();

        authority.set(new Classification(Set.of(), Set.of()));

        assertThrows(SecurityException.class,
                () -> projection.find(tenant));

        assertThrows(SecurityException.class,
                projection::synchronize);
    }

    @Test
    void acceptanceIdentityDenied() {
        publish(50);

        authority.set(new Classification(
                Set.of(tenant), Set.of(tenant)));

        assertThrows(SecurityException.class,
                projection::synchronize);
    }

    @Test
    void sourceFailureDoesNotExposeCachedSnapshot() throws Exception {
        publish(60);
        projection.synchronize();

        var unavailable = new GovernedAnalyticsProjection(
                repository, guard, () -> {
                    throw new IllegalStateException("Source unavailable");
                });

        assertThrows(IllegalStateException.class,
                () -> unavailable.find(tenant));
    }

    @Test
    void rejectsWrongSnapshotIdentity() {
        var invalid = new ObjectMapper().createObjectNode()
                .put("tenantId", "other")
                .put("schemaVersion", 1);

        assertThrows(IllegalArgumentException.class,
                () -> repository.reconcile(tenant, invalid));
    }

    @Test
    void projectionSurvivesClientReconnect() throws Exception {
        publish(70);
        projection.synchronize();

        try (var second = MongoArtifactConnection.open()) {
            var restored = new MongoTenantAnalyticsRepository(
                    second.getDatabase(MongoArtifactConnection.DATABASE));

            assertEquals(snapshot(70),
                    restored.find(tenant).orElseThrow());
        }
    }

    @Test
    void databaseDeniesArtifactModification() {
        var artifacts = new MongoAgentArtifactRepository(database);

        artifacts.store(new AgentArtifact(
                tenant, "immutable-db", "acceptance", "{}"));

        var exception = assertThrows(MongoCommandException.class,
                () -> database.getCollection("agent_artifacts")
                        .updateOne(eq("tenantId", tenant),
                                set("payload", "modified")));

        assertEquals(13, exception.getErrorCode());
    }

    @Test
    void governedArtifactRejectsTenantMismatch() {
        var service = new GovernedArtifactService(
                new MongoAgentArtifactRepository(database), guard);

        assertThrows(SecurityException.class,
                () -> service.store("other",
                        new AgentArtifact(
                                tenant, "mismatch", "acceptance", "{}")));
    }

    @Test
    void governedArtifactAllowsAdmissionAndDeniesRevocation()
            throws Exception {

        var service = new GovernedArtifactService(
                new MongoAgentArtifactRepository(database), guard);

        var artifact = new AgentArtifact(
                tenant, "governed", "acceptance", "{}");

        service.store(tenant, artifact);

        assertEquals(artifact,
                service.find(tenant, "governed").orElseThrow());

        authority.set(new Classification(Set.of(), Set.of()));

        assertThrows(SecurityException.class,
                () -> service.find(tenant, "governed"));

        assertThrows(SecurityException.class,
                () -> service.store(tenant, artifact));
    }

    @Test
    void actualPostgresAuthorityRejectsUnknownTenant() {
        assertThrows(SecurityException.class,
                () -> new TenantAdmissionGuard()
                        .requireOperational(tenant));
    }
}
