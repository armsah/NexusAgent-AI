package ai.nexusagent.events.persistence;

import ai.nexusagent.events.streaming.AuthoritativeTenantSnapshotExport;
import ai.nexusagent.events.streaming.PostgresTenantAdmissionRegistry;
import ai.nexusagent.events.streaming.StreamGeneration;
import ai.nexusagent.events.streaming.TenantMetrics;

import com.fasterxml.jackson.databind.JsonNode;
import com.mongodb.client.MongoClient;
import com.mongodb.client.MongoDatabase;

import org.junit.jupiter.api.*;

import java.util.Map;
import java.util.Set;
import java.util.concurrent.atomic.AtomicInteger;
import java.util.concurrent.atomic.AtomicReference;

import static org.junit.jupiter.api.Assertions.*;

class LiveNoSqlCrossSystemTest {

    private static MongoClient client;
    private static MongoDatabase database;
    private static String tenant;
    private static String bootstrap;

    @BeforeAll
    static void connect() {
        tenant = System.getenv("NEXUS_MONGO_ACCEPTANCE_TENANT");

        assertNotNull(tenant);
        assertTrue(tenant.matches("e81-acceptance-[a-f0-9]{32}"));

        bootstrap = System.getenv().getOrDefault(
                "NEXUS_KAFKA_BOOTSTRAP_SERVERS",
                "localhost:19092");

        client = MongoArtifactConnection.open();
        database = client.getDatabase(
                MongoArtifactConnection.DATABASE);
    }

    @BeforeEach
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

    @Test
    void actualKafkaPostgresMongoReconciliation() throws Exception {
        var classification =
                PostgresTenantAdmissionRegistry.readFromEnvironment(
                        StreamGeneration.PROSPECTIVE);

        var expected = AuthoritativeTenantSnapshotExport.read(
                bootstrap, StreamGeneration.PROSPECTIVE);

        assertTrue(classification.operational()
                .containsAll(expected.keySet()));

        assertTrue(expected.keySet().stream()
                .noneMatch(classification.acceptance()::contains));

        var projection = new GovernedAnalyticsProjection(
                database, bootstrap);

        assertEquals(expected.size(), projection.synchronize());

        for (var entry : expected.entrySet()) {
            assertEquivalent(entry.getValue(),
                    projection.find(entry.getKey()).orElseThrow());
        }

        assertThrows(SecurityException.class,
                () -> projection.find(tenant));

        System.out.println(
                "ACTUAL_CROSS_SYSTEM_RECONCILIATION_PASSED count="
                + expected.size());
    }

    @Test
    void nonemptyProjectionRebuildAndReplay() throws Exception {
        var snapshot = TenantMetrics.empty(tenant);
        var source = Map.<String, JsonNode>of(tenant, snapshot);

        var admission = new TenantAdmissionGuard(() ->
                new PostgresTenantAdmissionRegistry.Classification(
                        Set.of(), Set.of(tenant)));

        var first = new GovernedAnalyticsProjection(
                new MongoTenantAnalyticsRepository(database),
                admission, () -> source);

        assertEquals(1, first.synchronize());

        try (var secondClient = MongoArtifactConnection.open()) {
            var second = new GovernedAnalyticsProjection(
                    new MongoTenantAnalyticsRepository(
                            secondClient.getDatabase(
                                    MongoArtifactConnection.DATABASE)),
                    admission, () -> source);

            assertEquivalent(snapshot,
                    second.find(tenant).orElseThrow());

            assertEquals(1, second.synchronize());

            assertEquivalent(snapshot,
                    second.find(tenant).orElseThrow());
        }

        System.out.println(
                "ISOLATED_NONEMPTY_REBUILD_REPLAY_PASSED");
    }

    @Test
    void changingSourceDuringReadDenied() throws Exception {
        var first = TenantMetrics.empty(tenant);
        var second = first.deepCopy().put("acceptedEvents", 1);

        var admission = new TenantAdmissionGuard(() ->
                new PostgresTenantAdmissionRegistry.Classification(
                        Set.of(), Set.of(tenant)));

        var repository =
                new MongoTenantAnalyticsRepository(database);

        repository.reconcile(tenant, first);

        var reads = new AtomicInteger();

        var projection = new GovernedAnalyticsProjection(
                repository, admission,
                () -> Map.of(tenant,
                        reads.incrementAndGet() == 1
                                ? first : second));

        assertThrows(IllegalStateException.class,
                () -> projection.find(tenant));
    }

    @Test
    void independentWriterStalenessDetectedAndRepaired()
            throws Exception {

        var old = TenantMetrics.empty(tenant);
        var current = old.deepCopy().put("acceptedEvents", 2);

        var authority = new TenantAdmissionGuard(() ->
                new PostgresTenantAdmissionRegistry.Classification(
                        Set.of(), Set.of(tenant)));

        var repository =
                new MongoTenantAnalyticsRepository(database);

        var projection = new GovernedAnalyticsProjection(
                repository, authority,
                () -> Map.of(tenant, current));

        projection.synchronize();

        try (var other = MongoArtifactConnection.open()) {
            var independent = new MongoTenantAnalyticsRepository(
                    other.getDatabase(MongoArtifactConnection.DATABASE));

            assertThrows(IllegalStateException.class,
                    () -> independent.reconcile(tenant, old));
        }

        projection.synchronize();

        assertEquivalent(current,
                projection.find(tenant).orElseThrow());
    }

    @Test
    void actualAuthorityDeniesUnknownArtifactAccess() {
        var service = new GovernedArtifactService(
                new MongoAgentArtifactRepository(database));

        assertThrows(SecurityException.class,
                () -> service.store(tenant,
                        new AgentArtifact(
                                tenant, "denied", "trace", "{}")));

        assertThrows(SecurityException.class,
                () -> service.find(tenant, "denied"));
    }

    @Test
    void artifactReadRechecksAdmission() throws Exception {
        var repository = new MongoAgentArtifactRepository(database);

        repository.store(new AgentArtifact(
                tenant, "read-revocation", "acceptance", "{}"));

        var calls = new AtomicInteger();

        var guard = new TenantAdmissionGuard(() ->
                new PostgresTenantAdmissionRegistry.Classification(
                        Set.of(),
                        calls.incrementAndGet() == 1
                                ? Set.of(tenant) : Set.of()));

        var service = new GovernedArtifactService(repository, guard);

        assertThrows(SecurityException.class,
                () -> service.find(tenant, "read-revocation"));
    }

    private static void assertEquivalent(JsonNode expected, JsonNode actual)
            throws Exception {

        assertTrue(
                GovernedAnalyticsProjection.equivalent(expected, actual),
                "Persisted snapshot differs from expected snapshot");
    }

    @Test
    void numericNodeWidthDoesNotProduceFalseStaleness()
            throws Exception {

        var factory = com.fasterxml.jackson.databind.node.JsonNodeFactory.instance;

        var first = factory.objectNode()
                .put("count", 1);

        var second = factory.objectNode()
                .put("count", 1L);

        assertNotEquals(first, second);

        assertTrue(
                GovernedAnalyticsProjection.equivalent(first, second));
    }

    @Test
    void numericNormalizationPreservesActualDifferences()
            throws Exception {

        var factory = com.fasterxml.jackson.databind.node.JsonNodeFactory.instance;

        assertFalse(GovernedAnalyticsProjection.equivalent(
                factory.objectNode().put("count", 1L),
                factory.objectNode().put("count", 2L)));

        assertFalse(GovernedAnalyticsProjection.equivalent(
                factory.objectNode().put("count", 1),
                factory.objectNode().put("count", "1")));

        assertFalse(GovernedAnalyticsProjection.equivalent(
                factory.objectNode().put("count", 1),
                null));
    }
}
