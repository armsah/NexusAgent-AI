package ai.nexusagent.events.streaming;

import java.util.HashMap;
import java.util.Map;
import java.util.Objects;
import java.util.Set;

public final class OperationalSnapshotAdmission {

    private OperationalSnapshotAdmission() {}

    public enum Disposition {
        ADMITTED_OPERATIONAL,
        PRESERVED_REGISTERED_ACCEPTANCE,
        PRESERVED_UNVERIFIED
    }

    public static Disposition classify(
            String tenant,
            Set<String> admittedTenants,
            Set<String> acceptanceTenants) {

        Objects.requireNonNull(tenant);
        Objects.requireNonNull(admittedTenants);
        Objects.requireNonNull(acceptanceTenants);

        if (acceptanceTenants.contains(tenant)) {
            return Disposition.PRESERVED_REGISTERED_ACCEPTANCE;
        }

        if (admittedTenants.contains(tenant)) {
            return Disposition.ADMITTED_OPERATIONAL;
        }

        return Disposition.PRESERVED_UNVERIFIED;
    }

    public static <T> Map<String, T> select(
            Map<String, T> snapshots,
            Set<String> admittedTenants,
            Set<String> acceptanceTenants) {

        var selected = new HashMap<String, T>();

        snapshots.forEach((tenant, snapshot) -> {
            if (classify(tenant, admittedTenants, acceptanceTenants)
                    == Disposition.ADMITTED_OPERATIONAL) {
                selected.put(tenant, snapshot);
            }
        });

        return Map.copyOf(selected);
    }
}
