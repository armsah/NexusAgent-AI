using Microsoft.EntityFrameworkCore;
using NexusAgent.Application.Abstractions;
using NexusAgent.Application.Agents;
using NexusAgent.Application.Workflows;
using NexusAgent.Infrastructure.Persistence;
using NexusAgent.Infrastructure.Persistence.Agents;

namespace NexusAgent.Infrastructure.Authorization;

public sealed class AgentExecutionRecoveryService(
    NexusAgentDbContext db,
    IWorkflowRepository workflows,
    AgentHarness harness)
{
    public async Task<int> RecoverBatchAsync(
        CancellationToken cancellationToken)
    {
        var store = new PostgresAgentExecutionStore(db);

        await store.FinalizeExpiredAuthenticatedExecutionsAsync(
            cancellationToken);

        var candidates =
            await store.DiscoverRecoveryCandidatesAsync(
                cancellationToken);

        var processed = 0;

        foreach (var candidate in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var caller = new WorkflowAccess(
                candidate.TenantId,
                candidate.RequesterId);

            var workflow = await workflows.GetByIdAsync(
                candidate.WorkflowId,
                cancellationToken);

            if (workflow is null || !caller.CanAccess(workflow))
                continue;

            var grant = await db
                .Set<AgentExecutionAuthorizationGrant>()
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    x => x.ExecutionId == candidate.ExecutionId,
                    cancellationToken);

            var now = DateTimeOffset.UtcNow;

            if (!AgentExecutionAuthorizationValidator.IsAuthorized(
                    grant,
                    candidate.ExecutionId,
                    candidate.WorkflowId,
                    caller.TenantId,
                    caller.RequesterId,
                    workflow.Request,
                    candidate.DeadlineAt,
                    now))
            {
                continue;
            }

            var remaining = candidate.DeadlineAt - now;

            if (remaining <= TimeSpan.Zero)
                continue;

            var timeout = remaining < TimeSpan.FromMinutes(5)
                ? remaining
                : TimeSpan.FromMinutes(5);

            var policy = new RecoveryAgentAuthorizationPolicy(grant!);

            var adapter = new BoundAgentExecutionRecoveryStore(
                store, candidate);

            var executor = new AuthorizedAgentExecutor(
                harness, workflows, policy);

            var coordinator = new DurableMultiAgentCoordinator(
                executor, adapter, workflows, policy);

            var request = new AgentRequest(
                candidate.ExecutionId,
                candidate.WorkflowId,
                candidate.TenantId,
                workflow.Request);

            try
            {
                await coordinator.ResumeAsync(
                    request, caller, timeout, cancellationToken);

                processed++;
            }
            catch (UnauthorizedAccessException)
            {
                // Authorization changed after discovery.
            }
            catch (OperationCanceledException)
                when (!cancellationToken.IsCancellationRequested)
            {
                // Execution-specific budget exhausted.
            }
        }

        return processed;
    }
}