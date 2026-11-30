package ai.nexusagent.events.persistence;

import com.fasterxml.jackson.databind.ObjectMapper;
import com.mongodb.client.MongoClient;
import com.mongodb.client.MongoDatabase;
import org.bson.Document;
import org.junit.jupiter.api.*;

import java.util.ConcurrentModificationException;

import static com.mongodb.client.model.Filters.eq;
import static org.junit.jupiter.api.Assertions.*;

class ProjectionConcurrencyTest {

    private static MongoClient client;
    private static MongoDatabase database;
    private static String tenant;

    @BeforeAll
    static void connect() {
        tenant = System.getenv("NEXUS_MONGO_ACCEPTANCE_TENANT");

        assertNotNull(tenant);
        assertTrue(tenant.matches("e81-acceptance-[a-f0-9]{32}"));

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

    private com.fasterxml.jackson.databind.JsonNode snapshot(int count) {
        return new ObjectMapper().createObjectNode()
                .put("tenantId", tenant)
                .put("schemaVersion", 1)
                .put("acceptedEvents", count);
    }

    @Test
    void staleObservedRevisionCannotOverwriteNewerWrite()
            throws Exception {

        var repository =
                new MongoTenantAnalyticsRepository(database);

        repository.reconcile(tenant, snapshot(10));

        var collection = database.getCollection("tenant_analytics");

        Document observed = collection.find(
                eq("tenantId", tenant)).first();

        assertNotNull(observed);
        assertInstanceOf(Long.class, observed.get("revision"));

        try (var independent = MongoArtifactConnection.open()) {
            new MongoTenantAnalyticsRepository(
                    independent.getDatabase(
                            MongoArtifactConnection.DATABASE))
                    .reconcile(tenant, snapshot(20));
        }

        assertThrows(ConcurrentModificationException.class,
                () -> repository.replaceObserved(
                        tenant, new Document(observed), observed));

        assertEquals(snapshot(20),
                repository.find(tenant).orElseThrow());

        assertEquals(
                observed.getLong("revision") + 1,
                collection.find(eq("tenantId", tenant))
                        .first().getLong("revision"));
    }

    @Test
    void reconciliationAdvancesRevisionAndPreservesIdentity()
            throws Exception {

        var repository =
                new MongoTenantAnalyticsRepository(database);

        repository.reconcile(tenant, snapshot(30));

        var collection = database.getCollection("tenant_analytics");

        var first = collection.find(eq("tenantId", tenant)).first();

        repository.reconcile(tenant, snapshot(31));

        var second = collection.find(eq("tenantId", tenant)).first();

        assertEquals(first.get("_id"), second.get("_id"));

        assertEquals(first.getLong("revision") + 1,
                second.getLong("revision"));

        assertEquals(1,
                collection.countDocuments(eq("tenantId", tenant)));

        assertEquals(snapshot(31),
                repository.find(tenant).orElseThrow());
    }
}
