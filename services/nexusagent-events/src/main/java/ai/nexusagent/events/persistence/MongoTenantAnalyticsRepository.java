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

        long sourceVersion = ProjectionVersionPolicy.version(snapshot);

        var payload = new AgentArtifact(
                tenant, "analytics-v2", "tenant-analytics",
                snapshot.toString());

        var document = new Document("tenantId", tenant)
                .append("generation", "v2")
                .append("schemaVersion", 1)
                .append("historicalCoverageComplete", false)
                .append("sourceVersion", sourceVersion)
                .append("payload", payload.payload())
                .append("payloadSha256", payload.payloadSha256());

        var identity = and(
                eq("tenantId", tenant),
                eq("generation", "v2"));

        var existing = collection.find(identity).first();

        if (existing == null) {
            document.append("revision", 1L);

            try {
                collection.insertOne(document);
            } catch (com.mongodb.MongoWriteException ex) {
                if (ex.getError().getCode() != 11000) {
                    throw ex;
                }

                throw new java.util.ConcurrentModificationException(
                        "Concurrent projection insertion; retry reconciliation");
            }

            return;
        }

        try {
            var previousPayload = existing.getString("payload");

            var previousArtifact = new AgentArtifact(
                    tenant, "analytics-v2", "tenant-analytics",
                    previousPayload);

            if (!previousArtifact.payloadSha256().equals(
                    existing.getString("payloadSha256"))) {
                throw new IllegalStateException(
                        "Existing projection integrity failure");
            }

            var previous = json.readTree(previousPayload);

            long previousVersion =
                    ProjectionVersionPolicy.version(previous);

            if (existing.containsKey("sourceVersion")
                    && !Long.valueOf(previousVersion).equals(
                            existing.get("sourceVersion"))) {
                throw new IllegalStateException(
                        "Existing projection version mismatch");
            }

            var decision = ProjectionVersionPolicy.evaluate(
                    previous, snapshot);

            if (decision ==
                    ProjectionVersionPolicy.Decision.IDENTICAL_REPLAY
                    && existing.containsKey("sourceVersion")) {
                return;
            }

            replaceObserved(tenant, document, existing);

        } catch (RuntimeException ex) {
            throw ex;
        } catch (Exception ex) {
            throw new IllegalStateException(
                    "Projection version verification failed", ex);
        }
    }

    void replaceObserved(
            String tenant, Document replacement, Document observed) {

        var revision = observed.get("revision");

        long nextRevision;

        if (revision == null) {
            nextRevision = 1L;
        } else if (revision instanceof Long value && value > 0) {
            nextRevision = Math.incrementExact(value);
        } else {
            throw new IllegalStateException("Invalid projection revision");
        }

        var revisionFilter = revision == null
                ? com.mongodb.client.model.Filters.exists("revision", false)
                : eq("revision", revision);

        replacement.put("revision", nextRevision);

        var result = collection.replaceOne(
                and(eq("tenantId", tenant),
                        eq("generation", "v2"),
                        eq("_id", observed.get("_id")),
                        revisionFilter),
                replacement,
                new ReplaceOptions().upsert(false));

        if (result.getMatchedCount() != 1) {
            throw new java.util.ConcurrentModificationException(
                    "Concurrent projection modification; retry reconciliation");
        }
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

        long sourceVersion = ProjectionVersionPolicy.version(snapshot);

        if (!Long.valueOf(sourceVersion).equals(
                document.get("sourceVersion"))) {
            throw new IllegalStateException(
                    "Projection source version integrity failure");
        }

        return Optional.of(snapshot);
    }
}
