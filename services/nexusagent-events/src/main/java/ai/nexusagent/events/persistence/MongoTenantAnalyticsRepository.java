package ai.nexusagent.events.persistence;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import com.mongodb.client.MongoCollection;
import com.mongodb.client.MongoDatabase;
import com.mongodb.client.model.ReplaceOptions;
import org.bson.Document;

import java.util.Optional;

import static com.mongodb.client.model.Filters.and;
import static com.mongodb.client.model.Filters.eq;

final class MongoTenantAnalyticsRepository {

    private final MongoCollection<Document> collection;
    private final ObjectMapper json = new ObjectMapper();

    MongoTenantAnalyticsRepository(MongoDatabase database) {
        if (!MongoArtifactConnection.DATABASE.equals(database.getName())) {
            throw new IllegalArgumentException("Unexpected database");
        }

        collection = database.getCollection("tenant_analytics");
    }

    void reconcile(String tenant, JsonNode snapshot) {
        AgentArtifact.validateIdentity(tenant, 256);

        if (snapshot == null || !snapshot.isObject()
                || !tenant.equals(snapshot.path("tenantId").asText())
                || snapshot.path("schemaVersion").asInt(-1) != 1) {
            throw new IllegalArgumentException("Invalid snapshot");
        }

        var payload = new AgentArtifact(
                tenant, "analytics-v2", "tenant-analytics",
                snapshot.toString());

        var document = new Document("tenantId", tenant)
                .append("generation", "v2")
                .append("schemaVersion", 1)
                .append("historicalCoverageComplete", false)
                .append("payload", payload.payload())
                .append("payloadSha256", payload.payloadSha256());

        collection.replaceOne(
                and(eq("tenantId", tenant), eq("generation", "v2")),
                document,
                new ReplaceOptions().upsert(true));
    }

    Optional<JsonNode> find(String tenant) throws Exception {
        AgentArtifact.validateIdentity(tenant, 256);

        var document = collection.find(and(
                eq("tenantId", tenant),
                eq("generation", "v2"))).first();

        if (document == null) {
            return Optional.empty();
        }

        var artifact = new AgentArtifact(
                tenant, "analytics-v2", "tenant-analytics",
                document.getString("payload"));

        if (!artifact.payloadSha256().equals(
                document.getString("payloadSha256"))
                || !Integer.valueOf(1).equals(
                        document.getInteger("schemaVersion"))
                || !Boolean.FALSE.equals(
                        document.getBoolean("historicalCoverageComplete"))) {
            throw new IllegalStateException("Projection integrity failure");
        }

        JsonNode snapshot = json.readTree(artifact.payload());

        if (!snapshot.isObject()
                || !tenant.equals(snapshot.path("tenantId").asText())
                || snapshot.path("schemaVersion").asInt(-1) != 1) {
            throw new IllegalStateException("Projection identity failure");
        }

        return Optional.of(snapshot);
    }
}
