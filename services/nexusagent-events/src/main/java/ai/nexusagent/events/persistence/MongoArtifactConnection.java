package ai.nexusagent.events.persistence;

import com.mongodb.MongoClientSettings;
import com.mongodb.MongoCredential;
import com.mongodb.ServerAddress;
import com.mongodb.client.MongoClient;
import com.mongodb.client.MongoClients;

import java.util.List;
import java.util.Map;
import java.util.concurrent.TimeUnit;

public final class MongoArtifactConnection {

    public static final String DATABASE = "nexusagent_artifacts";

    private MongoArtifactConnection() {}

    public static MongoClient open() {
        return open(System.getenv());
    }

    public static MongoClient open(Map<String, String> environment) {
        String host = environment.getOrDefault(
                "NEXUS_MONGO_HOST", "127.0.0.1");

        int port = Integer.parseInt(environment.getOrDefault(
                "NEXUS_MONGO_PORT", "27017"));

        String user = environment.getOrDefault(
                "NEXUS_MONGO_USER", "nexusagent_artifact_writer");

        String password = environment.get("NEXUS_MONGO_PASSWORD");

        if (password == null || password.isBlank()) {
            throw new IllegalStateException(
                    "MongoDB credential required");
        }

        if (host.isBlank() || user.isBlank()
                || port < 1 || port > 65535) {
            throw new IllegalArgumentException(
                    "Invalid MongoDB connection configuration");
        }

        var settings = MongoClientSettings.builder()
                .credential(MongoCredential.createCredential(
                        user, DATABASE, password.toCharArray()))
                .applyToClusterSettings(builder -> builder
                        .hosts(List.of(new ServerAddress(host, port)))
                        .serverSelectionTimeout(5, TimeUnit.SECONDS))
                .applyToSocketSettings(builder -> builder
                        .connectTimeout(5, TimeUnit.SECONDS)
                        .readTimeout(10, TimeUnit.SECONDS))
                .retryWrites(false)
                .writeConcern(com.mongodb.WriteConcern.MAJORITY
                        .withJournal(true))
                .readConcern(com.mongodb.ReadConcern.LOCAL)
                .build();

        return MongoClients.create(settings);
    }
}
