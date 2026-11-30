using System;

namespace NexusAgent.Infrastructure.Authorization;

public sealed class AgentExecutionAuthorizationGrant
{
    public const string RecoveryScope = "agent-plan:resume";

    public Guid ExecutionId { get; init; }

    public Guid WorkflowId { get; init; }

    public required string TenantId { get; init; }

    public required string RequesterId { get; init; }

    public required string Scope { get; init; }

    public required string InputDigest { get; init; }

    public DateTimeOffset AuthorizedAt { get; init; }

    public DateTimeOffset ExpiresAt { get; init; }
}