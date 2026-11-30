package ai.nexusagent.events.persistence;

public final class AnalyticsProjectionSync {

    private AnalyticsProjectionSync() {}

    public static void main(String[] args) throws Exception {
        if (args.length != 1 || args[0].isBlank()) {
            throw new IllegalArgumentException("Usage: <Kafka bootstrap>");
        }

        try (var client = MongoArtifactConnection.open()) {
            var projection = new GovernedAnalyticsProjection(
                    client.getDatabase(MongoArtifactConnection.DATABASE),
                    args[0]);

            int count = projection.synchronize();

            System.out.println("PROJECTION_SYNC_PASSED count=" + count);
        }
    }
}
