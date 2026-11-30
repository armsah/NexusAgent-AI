using System.Security.Cryptography;
using NexusAgent.Infrastructure.Authorization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using NexusAgent.Application.Agents;
using NexusAgent.Application.Workflows;

namespace NexusAgent.Infrastructure.Persistence.Agents;

public sealed class PostgresAgentExecutionStore(
    NexusAgentDbContext db) :
    IDurableAgentExecutionStore,
    IAuthenticatedAgentExecutionAdmission
{
    private IQueryable<AgentExecutionState> Owned(WorkflowAccess caller) =>
        db.AgentExecutions.Where(x =>
            x.TenantId == caller.TenantId &&
            x.RequesterId == caller.RequesterId &&
            db.Workflows.Any(w =>
                w.Id == x.WorkflowId &&
                w.TenantId == caller.TenantId &&
                w.RequesterId == caller.RequesterId));

    private static DurableAgentExecution Snapshot(AgentExecutionState x) =>
        new(x.Id, x.WorkflowId, x.Status, x.NextStage,
            x.AttemptCount, x.DeadlineAt, x.FinalAnswer, x.FailureCode);

    public Task<DurableAgentExecution> CreateOrGetAsync(
        Guid executionId, Guid workflowId, WorkflowAccess caller,
        TimeSpan timeout, CancellationToken cancellationToken) =>
        CreateOrGetCoreAsync(
            executionId, workflowId, caller,
            timeout, null, cancellationToken);

    public Task<DurableAgentExecution> AdmitAuthenticatedAsync(
        Guid executionId,
        Guid workflowId,
        WorkflowAccess caller,
        string authorizedInput,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(authorizedInput);

        return CreateOrGetCoreAsync(
            executionId, workflowId, caller,
            timeout, authorizedInput, cancellationToken);
    }

    private async Task<DurableAgentExecution> CreateOrGetCoreAsync(
        Guid executionId,
        Guid workflowId,
        WorkflowAccess caller,
        TimeSpan timeout,
        string? authorizedInput,
        CancellationToken cancellationToken)
    {
        BoundedAgentPlan.ValidateTimeout(timeout);

        if (executionId == Guid.Empty || workflowId == Guid.Empty)
            throw new ArgumentException("Execution and workflow IDs are required.");

        await using var transaction =
            await db.Database.BeginTransactionAsync(cancellationToken);

        var workflow = await db.Workflows.AsNoTracking()
            .SingleOrDefaultAsync(w => w.Id == workflowId, cancellationToken);

        if (workflow is null || !caller.CanAccess(workflow))
            throw new UnauthorizedAccessException();

        if (string.IsNullOrWhiteSpace(workflow.Request) ||
            workflow.Request.Length > 2000)
            throw new ArgumentException("Invalid workflow request.");

        if (authorizedInput is not null &&
            !string.Equals(
                workflow.Request,
                authorizedInput,
                StringComparison.Ordinal))
        {
            throw new UnauthorizedAccessException(
                "Authorized workflow input mismatch.");
        }

        var digest = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(workflow.Request)));

        var now = (await db.Database
            .SqlQueryRaw<DateTimeOffset>(
                """SELECT clock_timestamp() AS "Value" """)
            .ToListAsync(cancellationToken)).Single();

        var deadline = now.Add(timeout);

        var inserted = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO agent_executions
            ("Id","WorkflowId","TenantId","RequesterId","RequestDigest",
             "Status","PlanVersion","NextStage","AttemptCount",
             "CreatedAt","UpdatedAt","DeadlineAt")
            VALUES
            ({executionId},{workflowId},{caller.TenantId},{caller.RequesterId},
             {digest},'Pending',{BoundedAgentPlan.Version},0,0,
             {now},{now},{deadline})
            ON CONFLICT ("Id") DO NOTHING
            """, cancellationToken);

        var state = await Owned(caller).AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == executionId, cancellationToken);

        if (state is null ||
            state.WorkflowId != workflowId ||
            state.RequestDigest != digest ||
            state.PlanVersion != BoundedAgentPlan.Version)
            throw new UnauthorizedAccessException("Execution binding mismatch.");

        if (authorizedInput is not null && inserted == 1)
        {
            var grant = AgentExecutionAuthorizationGrantFactory.Create(
                executionId,
                workflowId,
                caller.TenantId,
                caller.RequesterId,
                authorizedInput,
                now,
                deadline);

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO agent_execution_authorization_grants
                ("ExecutionId","WorkflowId","TenantId","RequesterId",
                 "Scope","InputDigest","AuthorizedAt","ExpiresAt")
                VALUES
                ({grant.ExecutionId},{grant.WorkflowId},
                 {grant.TenantId},{grant.RequesterId},
                 {grant.Scope},{grant.InputDigest},
                 {grant.AuthorizedAt},{grant.ExpiresAt})
                """, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);

        return Snapshot(state);
    }

    public async Task<DurableAgentExecution?> GetAsync(
        Guid executionId, WorkflowAccess caller,
        CancellationToken cancellationToken)
    {
        var state = await Owned(caller).AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == executionId, cancellationToken);

        return state is null ? null : Snapshot(state);
    }

    public Task<AgentExecutionLease?> TryClaimAsync(
        Guid executionId, WorkflowAccess caller,
        CancellationToken cancellationToken) =>
        TryClaimCoreAsync(
            executionId, caller, false, cancellationToken);

    internal Task<AgentExecutionLease?> TryClaimRecoveryAsync(
        Guid executionId,
        WorkflowAccess caller,
        CancellationToken cancellationToken) =>
        TryClaimCoreAsync(
            executionId, caller, true, cancellationToken);

    private async Task<AgentExecutionLease?> TryClaimCoreAsync(
        Guid executionId,
        WorkflowAccess caller,
        bool requireRecoveryGrant,
        CancellationToken cancellationToken)
    {
        await using var transaction =
            await db.Database.BeginTransactionAsync(cancellationToken);

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            SELECT "Id" FROM agent_executions
            WHERE "Id" = {executionId}
              AND "TenantId" = {caller.TenantId}
              AND "RequesterId" = {caller.RequesterId}
            FOR UPDATE
            """, cancellationToken);

        var now = (await db.Database
            .SqlQueryRaw<DateTimeOffset>(
                """SELECT clock_timestamp() AS "Value" """)
            .ToListAsync(cancellationToken)).Single();
        if (requireRecoveryGrant &&
            !await HasValidRecoveryGrantAsync(
                executionId, caller, now, cancellationToken))
        {
            return null;
        }

        if (requireRecoveryGrant)
        {
            now = (await db.Database
                .SqlQueryRaw<DateTimeOffset>(
                    """SELECT clock_timestamp() AS "Value" """)
                .ToListAsync(cancellationToken)).Single();
        }

        var token = Guid.NewGuid();

        var query = Owned(caller).Where(x =>
            x.Id == executionId &&
            (x.Status == "Pending" ||
             (x.Status == "Running" && x.LeaseExpiresAt <= now)));

        await query.Where(x =>
                x.DeadlineAt <= now ||
                x.AttemptCount >= BoundedAgentPlan.MaxAttemptsPerStage)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, "Failed")
                .SetProperty(x => x.FailureCode, "ExecutionBudgetExhausted")
                .SetProperty(x => x.LeaseToken, (Guid?)null)
                .SetProperty(x => x.LeaseExpiresAt, (DateTimeOffset?)null)
                .SetProperty(x => x.UpdatedAt, now), cancellationToken);

        var expires = now.Add(BoundedAgentPlan.MaximumLease);

        var count = await query.Where(x =>
                x.DeadlineAt > now &&
                x.NextStage < BoundedAgentPlan.StageCount &&
                x.AttemptCount < BoundedAgentPlan.MaxAttemptsPerStage &&
                x.PlanVersion == BoundedAgentPlan.Version)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, "Running")
                .SetProperty(x => x.LeaseToken, (Guid?)token)
                .SetProperty(x => x.LeaseExpiresAt,
                    x => x.DeadlineAt < expires ? x.DeadlineAt : expires)
                .SetProperty(x => x.AttemptCount, x => x.AttemptCount + 1)
                .SetProperty(x => x.UpdatedAt, now), cancellationToken);

        if (count != 1)
        {
            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        var state = await Owned(caller).AsNoTracking()
            .SingleOrDefaultAsync(x =>
                x.Id == executionId && x.LeaseToken == token,
                cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return state is null ? null : new AgentExecutionLease(
            state.Id, token, state.NextStage, state.AttemptCount,
            state.LeaseExpiresAt!.Value, state.DeadlineAt);
    }

    private async Task<bool> HasValidRecoveryGrantAsync(
        Guid executionId,
        WorkflowAccess caller,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var execution = await Owned(caller)
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.Id == executionId,
                cancellationToken);

        if (execution is null ||
            execution.Status is not ("Pending" or "Running") ||
            execution.PlanVersion != BoundedAgentPlan.Version)
        {
            return false;
        }

        // Lock the grant for the duration of the claim transaction.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            SELECT "ExecutionId"
            FROM agent_execution_authorization_grants
            WHERE "ExecutionId" = {executionId}
            FOR SHARE
            """, cancellationToken);

        var grant = await db
            .Set<AgentExecutionAuthorizationGrant>()
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.ExecutionId == executionId,
                cancellationToken);

        var workflow = await db.Workflows
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.Id == execution.WorkflowId,
                cancellationToken);

        if (workflow is null ||
            !caller.CanAccess(workflow))
        {
            return false;
        }

        var digest = Convert.ToHexString(
            SHA256.HashData(
                Encoding.UTF8.GetBytes(workflow.Request)));

        if (!string.Equals(
                execution.RequestDigest,
                digest,
                StringComparison.Ordinal))
        {
            return false;
        }

        // Refresh database time after potentially blocking reads.
        var checkedAt = (await db.Database
            .SqlQueryRaw<DateTimeOffset>(
                """SELECT clock_timestamp() AS "Value" """)
            .ToListAsync(cancellationToken)).Single();

        return AgentExecutionAuthorizationValidator.IsAuthorized(
            grant,
            execution.Id,
            execution.WorkflowId,
            caller.TenantId,
            caller.RequesterId,
            workflow.Request,
            execution.DeadlineAt,
            checkedAt);
    }

    public async Task<int> FinalizeExpiredAuthenticatedExecutionsAsync(
        CancellationToken cancellationToken)
    {
        return await db.Database.ExecuteSqlRawAsync(
            """
            UPDATE agent_executions AS e
            SET
                "Status" = 'Failed',
                "FailureCode" = 'ExecutionBudgetExhausted',
                "LeaseToken" = NULL,
                "LeaseExpiresAt" = NULL,
                "UpdatedAt" = clock_timestamp()
            WHERE e."Status" IN ('Pending', 'Running')
              AND e."DeadlineAt" <= clock_timestamp()
              AND EXISTS (
                  SELECT 1
                  FROM agent_execution_authorization_grants AS g
                  WHERE g."ExecutionId" = e."Id"
                    AND g."WorkflowId" = e."WorkflowId"
                    AND g."TenantId" = e."TenantId"
                    AND g."RequesterId" = e."RequesterId"
                    AND g."Scope" = 'agent-plan:resume'
                    AND g."ExpiresAt" = e."DeadlineAt"
              )
            """,
            cancellationToken);
    }

    internal async Task<IReadOnlyList<AgentExecutionRecoveryCandidate>>
        DiscoverRecoveryCandidatesAsync(
            CancellationToken cancellationToken)
    {
        var now = (await db.Database
            .SqlQueryRaw<DateTimeOffset>(
                """SELECT clock_timestamp() AS "Value" """)
            .ToListAsync(cancellationToken)).Single();

        var candidates = await (
            from execution in db.AgentExecutions.AsNoTracking()
            join grant in db.Set<AgentExecutionAuthorizationGrant>()
                .AsNoTracking()
                on execution.Id equals grant.ExecutionId
            join workflow in db.Workflows.AsNoTracking()
                on execution.WorkflowId equals workflow.Id
            where
                grant.Scope ==
                    AgentExecutionAuthorizationGrant.RecoveryScope &&
                grant.AuthorizedAt <= now &&
                grant.ExpiresAt > now &&
                grant.ExpiresAt == execution.DeadlineAt &&
                grant.WorkflowId == execution.WorkflowId &&
                grant.TenantId == execution.TenantId &&
                grant.RequesterId == execution.RequesterId &&
                workflow.TenantId == execution.TenantId &&
                workflow.RequesterId == execution.RequesterId &&
                execution.PlanVersion == BoundedAgentPlan.Version &&
                execution.DeadlineAt > now &&
                execution.NextStage < BoundedAgentPlan.StageCount &&
                execution.AttemptCount <
                    BoundedAgentPlan.MaxAttemptsPerStage &&
                (execution.Status == "Pending" ||
                 (execution.Status == "Running" &&
                  execution.LeaseExpiresAt <= now))
            orderby execution.CreatedAt, execution.Id
            select new
            {
                Execution = execution,
                Grant = grant,
                Input = workflow.Request
            })
            .Take(32)
            .ToListAsync(cancellationToken);

        return candidates
            .Where(x =>
                AgentExecutionAuthorizationValidator.IsAuthorized(
                    x.Grant,
                    x.Execution.Id,
                    x.Execution.WorkflowId,
                    x.Execution.TenantId,
                    x.Execution.RequesterId,
                    x.Input,
                    x.Execution.DeadlineAt,
                    now) &&
                string.Equals(
                    x.Execution.RequestDigest,
                    Convert.ToHexString(
                        SHA256.HashData(
                            Encoding.UTF8.GetBytes(x.Input))),
                    StringComparison.Ordinal))
            .Select(x => new AgentExecutionRecoveryCandidate(
                x.Execution.Id,
                x.Execution.WorkflowId,
                x.Execution.TenantId,
                x.Execution.RequesterId,
                x.Grant.InputDigest,
                x.Execution.DeadlineAt))
            .ToArray();
    }

    public async Task<IReadOnlyList<AgentMemoryCheckpoint>> ReadMemoryAsync(
        Guid executionId, WorkflowAccess caller,
        CancellationToken cancellationToken)
    {
        return await db.AgentExecutionCheckpoints.AsNoTracking()
            .Where(x => x.ExecutionId == executionId &&
                Owned(caller).Any(e => e.Id == x.ExecutionId))
            .OrderBy(x => x.StageNumber)
            .Select(x => new AgentMemoryCheckpoint(
                x.StageNumber, x.InvocationId, x.AgentName,
                x.Succeeded, x.Output))
            .ToArrayAsync(cancellationToken);
    }

    private IQueryable<AgentExecutionState> Fenced(
        AgentExecutionLease lease, WorkflowAccess caller) =>
        Owned(caller).Where(x =>
            x.Id == lease.ExecutionId &&
            x.Status == "Running" &&
            x.LeaseToken == lease.LeaseToken &&
            x.NextStage == lease.Stage &&
            x.AttemptCount == lease.Attempt &&
            x.LeaseExpiresAt > DateTimeOffset.UtcNow &&
            x.DeadlineAt > DateTimeOffset.UtcNow);

    private async Task<bool> LeaseStillValidAsync(
        DateTimeOffset expiresAt,
        DateTimeOffset deadlineAt,
        CancellationToken cancellationToken)
    {
        var now = (await db.Database
            .SqlQueryRaw<DateTimeOffset>(
                """SELECT clock_timestamp() AS "Value" """)
            .ToListAsync(cancellationToken)).Single();

        cancellationToken.ThrowIfCancellationRequested();

        return now < expiresAt && now < deadlineAt;
    }

    public Task<bool> CheckpointAsync(
        AgentExecutionLease lease, WorkflowAccess caller,
        AgentResult result, CancellationToken cancellationToken) =>
        CheckpointCoreAsync(
            lease, caller, result, false, cancellationToken);

    internal Task<bool> CheckpointRecoveryAsync(
        AgentExecutionLease lease, WorkflowAccess caller,
        AgentResult result, CancellationToken cancellationToken) =>
        CheckpointCoreAsync(
            lease, caller, result, true, cancellationToken);

    private async Task<bool> CheckpointCoreAsync(
        AgentExecutionLease lease, WorkflowAccess caller,
        AgentResult result, bool requireRecoveryGrant,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(result);

        var name = BoundedAgentPlan.GetAgentName(lease.Stage);
        var output = result.Output ?? "";

        if (output.Length > 32000 ||
            (lease.Stage == 3 && output.Length > 8000))
            throw new ArgumentException("Checkpoint exceeds output limits.");

        var now = DateTimeOffset.UtcNow;
        var completed = result.Succeeded &&
            lease.Stage == BoundedAgentPlan.StageCount - 1;

        var status = !result.Succeeded ? "Failed" :
            completed ? "Completed" : "Pending";

        await using var transaction =
            await db.Database.BeginTransactionAsync(cancellationToken);

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            SELECT "Id"
            FROM agent_executions
            WHERE "Id" = {lease.ExecutionId}
              AND "TenantId" = {caller.TenantId}
              AND "RequesterId" = {caller.RequesterId}
            FOR UPDATE
            """, cancellationToken);

        if (requireRecoveryGrant &&
            !await HasValidRecoveryGrantAsync(
                lease.ExecutionId,
                caller,
                DateTimeOffset.UtcNow,
                cancellationToken))
        {
            return false;
        }

        var persistedLease = await Fenced(lease, caller)
            .AsNoTracking()
            .SingleOrDefaultAsync(cancellationToken);

        if (persistedLease is null ||
            persistedLease.LeaseExpiresAt is null)
            return false;

        var checkedAt = (await db.Database
            .SqlQueryRaw<DateTimeOffset>(
                """SELECT clock_timestamp() AS "Value" """)
            .ToListAsync(cancellationToken)).Single();

        var count = await Fenced(lease, caller)
            .Where(x =>
                x.LeaseExpiresAt > checkedAt &&
                x.DeadlineAt > checkedAt)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, status)
                .SetProperty(x => x.NextStage, lease.Stage + 1)
                .SetProperty(x => x.AttemptCount, 0)
                .SetProperty(x => x.LeaseToken, (Guid?)null)
                .SetProperty(x => x.LeaseExpiresAt, (DateTimeOffset?)null)
                .SetProperty(x => x.FinalAnswer, completed ? output : null)
                .SetProperty(x => x.FailureCode,
                    result.Succeeded ? null : "AgentRejected")
                .SetProperty(x => x.UpdatedAt, now), cancellationToken);

        if (count != 1)
            return false;

        var invocationId = BoundedAgentPlan.GetInvocationId(
            lease.ExecutionId, lease.Stage);

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO agent_execution_checkpoints
            ("ExecutionId","StageNumber","InvocationId","AgentName",
             "Succeeded","Output","CompletedAt")
            VALUES
            ({lease.ExecutionId},{lease.Stage},{invocationId},{name},
             {result.Succeeded},{output},{now})
            """, cancellationToken);

        if (!await LeaseStillValidAsync(
                persistedLease.LeaseExpiresAt.Value,
                persistedLease.DeadlineAt,
                cancellationToken))
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public Task<bool> ReleaseForRetryAsync(
        AgentExecutionLease lease, WorkflowAccess caller,
        CancellationToken cancellationToken) =>
        ReleaseForRetryCoreAsync(
            lease, caller, false, cancellationToken);

    internal Task<bool> ReleaseRecoveryForRetryAsync(
        AgentExecutionLease lease, WorkflowAccess caller,
        CancellationToken cancellationToken) =>
        ReleaseForRetryCoreAsync(
            lease, caller, true, cancellationToken);

    private async Task<bool> ReleaseForRetryCoreAsync(
        AgentExecutionLease lease, WorkflowAccess caller,
        bool requireRecoveryGrant,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var exhausted =
            lease.Attempt >= BoundedAgentPlan.MaxAttemptsPerStage;

        await using var transaction =
            await db.Database.BeginTransactionAsync(cancellationToken);

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            SELECT "Id" FROM agent_executions
            WHERE "Id" = {lease.ExecutionId}
              AND "TenantId" = {caller.TenantId}
              AND "RequesterId" = {caller.RequesterId}
            FOR UPDATE
            """, cancellationToken);

        if (requireRecoveryGrant &&
            !await HasValidRecoveryGrantAsync(
                lease.ExecutionId,
                caller,
                DateTimeOffset.UtcNow,
                cancellationToken))
        {
            return false;
        }

        var persistedLease = await Fenced(lease, caller)
            .AsNoTracking()
            .SingleOrDefaultAsync(cancellationToken);

        if (persistedLease is null ||
            persistedLease.LeaseExpiresAt is null)
            return false;

        var checkedAt = (await db.Database
            .SqlQueryRaw<DateTimeOffset>(
                """SELECT clock_timestamp() AS "Value" """)
            .ToListAsync(cancellationToken)).Single();

        var released = await Fenced(lease, caller)
            .Where(x =>
                x.LeaseExpiresAt > checkedAt &&
                x.DeadlineAt > checkedAt)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status,
                    exhausted ? "Failed" : "Pending")
                .SetProperty(x => x.FailureCode,
                    exhausted ? "RetryBudgetExhausted" : null)
                .SetProperty(x => x.LeaseToken, (Guid?)null)
                .SetProperty(x => x.LeaseExpiresAt, (DateTimeOffset?)null)
                .SetProperty(x => x.UpdatedAt, now),
                cancellationToken) == 1;

        if (!await LeaseStillValidAsync(
                persistedLease.LeaseExpiresAt.Value,
                persistedLease.DeadlineAt,
                cancellationToken))
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        await transaction.CommitAsync(cancellationToken);
        return released;
    }

    public async Task<bool> CancelAsync(
        Guid executionId, WorkflowAccess caller,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;

        return await Owned(caller).Where(x =>
                x.Id == executionId &&
                (x.Status == "Pending" || x.Status == "Running"))
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, "Cancelled")
                .SetProperty(x => x.FailureCode, "Cancelled")
                .SetProperty(x => x.LeaseToken, (Guid?)null)
                .SetProperty(x => x.LeaseExpiresAt, (DateTimeOffset?)null)
                .SetProperty(x => x.UpdatedAt, now),
                cancellationToken) == 1;
    }
}