package ai.nexusagent.events.persistence;

import ai.nexusagent.events.streaming.AuthoritativeTenantSnapshotExport;
import ai.nexusagent.events.streaming.StreamGeneration;
import com.fasterxml.jackson.databind.JsonNode;
import com.mongodb.client.MongoDatabase;

import java.util.Map;
import java.util.Objects;
import java.util.Optional;

public final class GovernedAnalyticsProjection {

    @FunctionalInterface
    interface Source {
        Map<String, JsonNode> read() throws Exception;
    }

    private final MongoTenantAnalyticsRepository repository;
    private final TenantAdmissionGuard admission;
    private final Source source;

    public GovernedAnalyticsProjection(
            MongoDatabase database, String bootstrap) {

        this(new MongoTenantAnalyticsRepository(database),
                new TenantAdmissionGuard(),
                () -> AuthoritativeTenantSnapshotExport.read(
                        bootstrap, StreamGeneration.PROSPECTIVE));
    }

    GovernedAnalyticsProjection(
            MongoTenantAnalyticsRepository repository,
            TenantAdmissionGuard admission,
            Source source) {

        this.repository = Objects.requireNonNull(repository);
        this.admission = Objects.requireNonNull(admission);
        this.source = Objects.requireNonNull(source);
    }

    public synchronized int synchronize() throws Exception {
        var snapshots = source.read();

        for (String tenant : snapshots.keySet()) {
            admission.requireOperational(tenant);
        }

        int count = 0;

        for (var entry : snapshots.entrySet()) {
            admission.requireOperational(entry.getKey());
            repository.reconcile(entry.getKey(), entry.getValue());
            count++;
        }

        return count;
    }

    public synchronized Optional<JsonNode> find(
            String trustedTenant) throws Exception {

        admission.requireOperational(trustedTenant);

        // A retained MongoDB record alone cannot establish currentness.
        var current = source.read().get(trustedTenant);

        if (current == null) {
            return Optional.empty();
        }

        var persisted = repository.find(trustedTenant);

        admission.requireOperational(trustedTenant);

        if (persisted.isEmpty() || !equivalent(persisted.get(), current)) {
            throw new IllegalStateException(
                    "Projection is stale; reconciliation required");
        }

        var confirmed = source.read().get(trustedTenant);

        admission.requireOperational(trustedTenant);

        if (!equivalent(current, confirmed)) {
            throw new IllegalStateException(
                    "Source changed during projection read");
        }

        return persisted;
    }

    static boolean equivalent(JsonNode left, JsonNode right)
            throws com.fasterxml.jackson.core.JsonProcessingException {

        if (left == null || right == null) {
            return left == right;
        }

        var mapper = new com.fasterxml.jackson.databind.ObjectMapper()
                .enable(com.fasterxml.jackson.databind.DeserializationFeature
                        .USE_BIG_INTEGER_FOR_INTS)
                .enable(com.fasterxml.jackson.databind.DeserializationFeature
                        .USE_BIG_DECIMAL_FOR_FLOATS);

        return mapper.readTree(left.toString())
                .equals(mapper.readTree(right.toString()));
    }
}
