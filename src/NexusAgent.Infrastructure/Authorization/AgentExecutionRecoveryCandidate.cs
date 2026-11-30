namespace NexusAgent.Infrastructure.Authorization;

internal sealed record AgentExecutionRecoveryCandidate(
    Guid ExecutionId,
    Guid WorkflowId,
    string TenantId,
    string RequesterId,
    string InputDigest,
    DateTimeOffset DeadlineAt);