package ai.nexusagent.events.persistence;

import com.mongodb.MongoWriteException;
import com.mongodb.client.MongoCollection;
import com.mongodb.client.MongoDatabase;
import org.bson.Document;

import java.util.Objects;
import java.util.Optional;

import static com.mongodb.client.model.Filters.and;
import static com.mongodb.client.model.Filters.eq;

public final class MongoAgentArtifactRepository {

    public enum WriteResult {
        INSERTED,
        ALREADY_PRESENT
    }

    private final MongoCollection<Document> collection;

    public MongoAgentArtifactRepository(MongoDatabase database) {
        Objects.requireNonNull(database);

        if (!MongoArtifactConnection.DATABASE.equals(database.getName())) {
            throw new IllegalArgumentException(
                    "Unexpected artifact database");
        }

        collection = database.getCollection("agent_artifacts");
    }

    public WriteResult store(AgentArtifact artifact) {
        Objects.requireNonNull(artifact);

        var document = new Document("tenantId", artifact.tenantId())
                .append("artifactId", artifact.artifactId())
                .append("artifactType", artifact.artifactType())
                .append("schemaVersion", 1)
                .append("payload", artifact.payload())
                .append("payloadSha256", artifact.payloadSha256());

        try {
            collection.insertOne(document);
            return WriteResult.INSERTED;
        } catch (MongoWriteException ex) {
            if (ex.getError().getCode() != 11000) {
                throw ex;
            }

            AgentArtifact existing = find(
                    artifact.tenantId(), artifact.artifactId())
                    .orElseThrow(() -> new IllegalStateException(
                            "Duplicate artifact identity unresolved"));

            if (!existing.equals(artifact)) {
                throw new IllegalStateException(
                        "Conflicting immutable artifact replay");
            }

            return WriteResult.ALREADY_PRESENT;
        }
    }

    public Optional<AgentArtifact> find(
            String tenantId, String artifactId) {

        AgentArtifact.validateIdentity(tenantId, 256);
        AgentArtifact.validateIdentity(artifactId, 128);

        var document = collection.find(and(
                eq("tenantId", tenantId),
                eq("artifactId", artifactId))).first();

        if (document == null) {
            return Optional.empty();
        }

        if (!Integer.valueOf(1).equals(
                document.getInteger("schemaVersion"))) {
            throw new IllegalStateException(
                    "Unsupported artifact schema");
        }

        var artifact = new AgentArtifact(
                document.getString("tenantId"),
                document.getString("artifactId"),
                document.getString("artifactType"),
                document.getString("payload"));

        if (!tenantId.equals(artifact.tenantId())
                || !artifactId.equals(artifact.artifactId())
                || !artifact.payloadSha256().equals(
                        document.getString("payloadSha256"))) {
            throw new IllegalStateException(
                    "Artifact integrity verification failed");
        }

        return Optional.of(artifact);
    }
}
