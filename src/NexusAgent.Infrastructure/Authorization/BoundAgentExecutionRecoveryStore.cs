using NexusAgent.Application.Agents;
using NexusAgent.Application.Workflows;
using NexusAgent.Infrastructure.Persistence.Agents;

namespace NexusAgent.Infrastructure.Authorization;

internal sealed class BoundAgentExecutionRecoveryStore(
    PostgresAgentExecutionStore store,
    AgentExecutionRecoveryCandidate candidate)
    : IAgentExecutionRecoveryStore
{
    private void Demand(Guid executionId, WorkflowAccess caller)
    {
        if (executionId != candidate.ExecutionId ||
            !string.Equals(
                caller.TenantId,
                candidate.TenantId,
                StringComparison.Ordinal) ||
            !string.Equals(
                caller.RequesterId,
                candidate.RequesterId,
                StringComparison.Ordinal))
        {
            throw new UnauthorizedAccessException(
                "Recovery execution binding mismatch.");
        }
    }

    public Task<DurableAgentExecution> CreateOrGetAsync(
        Guid executionId,
        Guid workflowId,
        WorkflowAccess caller,
        TimeSpan timeout,
        CancellationToken cancellationToken) =>
        throw new UnauthorizedAccessException(
            "Recovery cannot create executions.");

    public async Task<DurableAgentExecution?> OpenRecoveryAsync(
        AgentRequest request,
        WorkflowAccess caller,
        CancellationToken cancellationToken)
    {
        Demand(request.ExecutionId, caller);

        if (request.WorkflowId != candidate.WorkflowId ||
            !string.Equals(
                request.TenantId,
                candidate.TenantId,
                StringComparison.Ordinal) ||
            !string.Equals(
                AgentExecutionAuthorizationValidator
                    .ComputeInputDigest(request.Input),
                candidate.InputDigest,
                StringComparison.Ordinal) ||
            candidate.DeadlineAt <= DateTimeOffset.UtcNow)
        {
            return null;
        }

        var state = await store.GetAsync(
            request.ExecutionId,
            caller,
            cancellationToken);

        return state is not null &&
            state.WorkflowId == candidate.WorkflowId &&
            state.DeadlineAt == candidate.DeadlineAt &&
            state.Status is ("Pending" or "Running")
                ? state
                : null;
    }

    public Task<DurableAgentExecution?> GetAsync(
        Guid executionId,
        WorkflowAccess caller,
        CancellationToken cancellationToken)
    {
        Demand(executionId, caller);

        return store.GetAsync(
            executionId, caller, cancellationToken);
    }

    public Task<AgentExecutionLease?> TryClaimAsync(
        Guid executionId,
        WorkflowAccess caller,
        CancellationToken cancellationToken)
    {
        Demand(executionId, caller);

        return store.TryClaimRecoveryAsync(
            executionId, caller, cancellationToken);
    }

    public Task<IReadOnlyList<AgentMemoryCheckpoint>> ReadMemoryAsync(
        Guid executionId,
        WorkflowAccess caller,
        CancellationToken cancellationToken)
    {
        Demand(executionId, caller);

        return store.ReadMemoryAsync(
            executionId, caller, cancellationToken);
    }

    public Task<bool> CheckpointAsync(
        AgentExecutionLease lease,
        WorkflowAccess caller,
        AgentResult result,
        CancellationToken cancellationToken)
    {
        Demand(lease.ExecutionId, caller);

        return store.CheckpointRecoveryAsync(
            lease, caller, result, cancellationToken);
    }

    public Task<bool> ReleaseForRetryAsync(
        AgentExecutionLease lease,
        WorkflowAccess caller,
        CancellationToken cancellationToken)
    {
        Demand(lease.ExecutionId, caller);

        return store.ReleaseRecoveryForRetryAsync(
            lease, caller, cancellationToken);
    }

    public Task<bool> CancelAsync(
        Guid executionId,
        WorkflowAccess caller,
        CancellationToken cancellationToken) =>
        throw new UnauthorizedAccessException(
            "Recovery cannot cancel executions.");
}