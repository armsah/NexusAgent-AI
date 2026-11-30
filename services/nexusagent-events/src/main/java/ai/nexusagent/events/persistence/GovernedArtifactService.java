package ai.nexusagent.events.persistence;

import java.sql.SQLException;
import java.util.Objects;
import java.util.Optional;

public final class GovernedArtifactService {

    private final MongoAgentArtifactRepository repository;
    private final TenantAdmissionGuard admission;

    public GovernedArtifactService(
            MongoAgentArtifactRepository repository) {
        this(repository, new TenantAdmissionGuard());
    }

    GovernedArtifactService(
            MongoAgentArtifactRepository repository,
            TenantAdmissionGuard admission) {

        this.repository = Objects.requireNonNull(repository);
        this.admission = Objects.requireNonNull(admission);
    }

    public MongoAgentArtifactRepository.WriteResult store(
            String trustedTenant, AgentArtifact artifact)
            throws SQLException {

        Objects.requireNonNull(artifact);

        if (!artifact.tenantId().equals(trustedTenant)) {
            throw new SecurityException("Artifact tenant mismatch");
        }

        admission.requireOperational(trustedTenant);

        return repository.store(artifact);
    }

    public Optional<AgentArtifact> find(
            String trustedTenant, String artifactId)
            throws SQLException {

        admission.requireOperational(trustedTenant);

        var result = repository.find(trustedTenant, artifactId);

        admission.requireOperational(trustedTenant);

        return result;
    }
}
