package ai.nexusagent.events.persistence;

import com.fasterxml.jackson.databind.JsonNode;

final class ProjectionVersionPolicy {

    enum Decision {
        ADVANCE,
        IDENTICAL_REPLAY
    }

    private ProjectionVersionPolicy() {}

    static long version(JsonNode snapshot) {
        if (snapshot == null || !snapshot.isObject()) {
            throw new IllegalArgumentException("Invalid snapshot");
        }

        var count = snapshot.path("acceptedEvents");

        if (!count.isIntegralNumber()
                || !count.canConvertToLong()
                || count.longValue() < 0) {
            throw new IllegalArgumentException(
                    "Invalid projection source version");
        }

        return count.longValue();
    }

    static Decision evaluate(JsonNode existing, JsonNode incoming)
            throws Exception {

        long previous = version(existing);
        long next = version(incoming);

        if (next < previous) {
            throw new IllegalStateException(
                    "Older source version cannot replace newer projection");
        }

        if (next == previous) {
            if (!GovernedAnalyticsProjection.equivalent(
                    existing, incoming)) {
                throw new IllegalStateException(
                        "Conflicting equal-version projection");
            }

            return Decision.IDENTICAL_REPLAY;
        }

        return Decision.ADVANCE;
    }
}
