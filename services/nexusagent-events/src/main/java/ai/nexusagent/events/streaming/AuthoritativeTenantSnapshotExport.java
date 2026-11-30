package ai.nexusagent.events.streaming;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;

import java.util.Map;

public final class AuthoritativeTenantSnapshotExport {

    private AuthoritativeTenantSnapshotExport() {
    }

    public static Map<String, JsonNode> read(
            String bootstrap,
            StreamGeneration generation) throws Exception {

        var classification =
                PostgresTenantAdmissionRegistry.readFromEnvironment(
                        generation);

        var raw = CurrentTenantSnapshotReader.read(
                bootstrap,
                generation,
                generation.topics().tenantAnalytics());

        return OperationalSnapshotAdmission.select(
                raw,
                classification.operational(),
                classification.acceptance());
    }

    public static void main(String[] args) throws Exception {

        if (args.length != 2) {
            throw new IllegalArgumentException(
                    "Usage: <bootstrap> <generation>");
        }

        var generation = StreamGeneration.resolve(args[1]);

        var snapshots = read(args[0], generation);

        System.out.println(new ObjectMapper().writeValueAsString(
                Map.of(
                        "generation", args[1],
                        "sourceTopic",
                        generation.topics().tenantAnalytics(),
                        "historicalCoverageComplete", false,
                        "admissionPolicy", "POSTGRESQL_AUTHORITY",
                        "snapshots", snapshots)));
    }
}
