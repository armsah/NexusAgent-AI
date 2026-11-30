using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace NexusAgent.Infrastructure.Authorization;

public sealed class AgentExecutionAuthorizationGrantConfiguration
    : IEntityTypeConfiguration<AgentExecutionAuthorizationGrant>
{
    public void Configure(
        EntityTypeBuilder<AgentExecutionAuthorizationGrant> entity)
    {
        entity.ToTable("agent_execution_authorization_grants", table =>
        {
            table.HasCheckConstraint(
                "ck_agent_grant_scope",
                "\"Scope\" = 'agent-plan:resume'");

            table.HasCheckConstraint(
                "ck_agent_grant_expiration",
                "\"ExpiresAt\" > \"AuthorizedAt\"");

            table.HasCheckConstraint(
                "ck_agent_grant_digest",
                "\"InputDigest\" ~ '^[0-9a-f]{64}$'");

            table.HasCheckConstraint(
                "ck_agent_grant_identity",
                "length(trim(\"TenantId\")) > 0 AND " +
                "length(trim(\"RequesterId\")) > 0");
        });

        entity.HasKey(x => x.ExecutionId);

        entity.HasOne<NexusAgent.Infrastructure.Persistence.Agents.AgentExecutionState>()
            .WithOne()
            .HasForeignKey<AgentExecutionAuthorizationGrant>(
                x => x.ExecutionId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.Property(x => x.ExecutionId)
            .ValueGeneratedNever();

        entity.Property(x => x.WorkflowId)
            .IsRequired();

        entity.Property(x => x.TenantId)
            .HasMaxLength(128)
            .IsRequired();

        entity.Property(x => x.RequesterId)
            .HasMaxLength(128)
            .IsRequired();

        entity.Property(x => x.Scope)
            .HasMaxLength(64)
            .IsRequired();

        entity.Property(x => x.InputDigest)
            .HasMaxLength(64)
            .IsRequired();

        entity.Property(x => x.AuthorizedAt)
            .IsRequired();

        entity.Property(x => x.ExpiresAt)
            .IsRequired();

        entity.HasIndex(x => x.ExpiresAt);

        entity.HasIndex(x => new
        {
            x.TenantId,
            x.RequesterId,
            x.WorkflowId
        });
    }
}