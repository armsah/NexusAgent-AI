using Microsoft.EntityFrameworkCore;
using NexusAgent.Application.Approvals;
using NexusAgent.Domain.Workflows;

namespace NexusAgent.Infrastructure.Persistence.Agents;

public sealed class PostgresApprovalStore(
    NexusAgentDbContext db) : IApprovalStore, IWorkflowToolExecutionStore, IWorkflowApprovalDiscovery
{
    public async Task<ApprovalRequest?> GetAsync(
        Guid approvalId,
        CancellationToken cancellationToken)
    {
        var state = await db.AgentApprovals.AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.Id == approvalId, cancellationToken);

        return state is null ? null : new ApprovalRequest(
            state.Id,
            new ApprovalAction(
                state.TenantId,
                state.RequesterId,
                state.ToolName,
                state.PayloadDigest),
            (ActionRisk)state.Risk,
            (ApprovalStatus)state.Status,
            state.ApproverId,
            state.CreatedAt,
            state.ExpiresAt,
            state.WorkflowId);
    }

    public async Task CreateAsync(
        ApprovalRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Action);

        if (request.ApprovalId == Guid.Empty ||
            request.Status != ApprovalStatus.Pending ||
            request.Risk is not (ActionRisk.High or ActionRisk.Critical) ||
            request.ApproverId is not null ||
            request.CreatedAt >= request.ExpiresAt ||
            request.ExpiresAt - request.CreatedAt > TimeSpan.FromHours(24) ||
            string.IsNullOrWhiteSpace(request.Action.TenantId) ||
            string.IsNullOrWhiteSpace(request.Action.RequesterId) ||
            string.IsNullOrWhiteSpace(request.Action.ToolName) ||
            string.IsNullOrWhiteSpace(request.Action.PayloadDigest) ||
            request.Action.TenantId.Length > 256 ||
            request.Action.RequesterId.Length > 256 ||
            request.Action.ToolName.Length > 256 ||
            request.Action.PayloadDigest.Length > 64)
        {
            throw new ArgumentException("Invalid approval request.");
        }

        var state = new AgentApprovalState
        {
            Id = request.ApprovalId,
            WorkflowId = request.WorkflowId,
            TenantId = request.Action.TenantId,
            RequesterId = request.Action.RequesterId,
            ToolName = request.Action.ToolName,
            PayloadDigest = request.Action.PayloadDigest,
            Risk = (int)request.Risk,
            Status = (int)ApprovalStatus.Pending,
            CreatedAt = request.CreatedAt.ToUniversalTime(),
            ExpiresAt = request.ExpiresAt.ToUniversalTime()
        };

        await using var transaction =
            await db.Database.BeginTransactionAsync(cancellationToken);

        Workflow? workflow = null;

        try
        {
            if (request.WorkflowId is Guid workflowId)
            {
                workflow = await db.Workflows.Include(x => x.Steps)
                    .SingleOrDefaultAsync(x =>
                        x.Id == workflowId &&
                        x.TenantId == request.Action.TenantId &&
                        x.RequesterId == request.Action.RequesterId,
                        cancellationToken);

                if (workflow is null ||
                    workflow.Status != WorkflowStatus.Running)
                {
                    throw new InvalidOperationException(
                        "Workflow is not eligible for approval.");
                }

                workflow.WaitForApproval(request.CreatedAt);
            }

            db.AgentApprovals.Add(state);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        finally
        {
            db.Entry(state).State = EntityState.Detached;
            if (workflow is not null)
                db.Entry(workflow).State = EntityState.Detached;
        }
    }

    public async Task<bool> DecideAsync(
        Guid approvalId,
        string approverId,
        bool approved,
        DateTimeOffset now,
        CancellationToken cancellationToken,
        string? tenantId = null)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(approverId) ||
            approverId.Length > 256)
            return false;

        now = now.ToUniversalTime();

        await using var transaction =
            await db.Database.BeginTransactionAsync(cancellationToken);

        var pending = db.AgentApprovals.Where(x =>
            x.Id == approvalId &&
            x.Status == (int)ApprovalStatus.Pending &&
            x.RequesterId != approverId &&
            (tenantId == null
                ? x.WorkflowId == null
                : x.TenantId == tenantId));

        var state = await pending.AsNoTracking()
            .SingleOrDefaultAsync(cancellationToken);

        if (state is null)
            return false;

        if (state.ExpiresAt <= now)
        {
            var expired = await pending.Where(x => x.ExpiresAt <= now)
                .ExecuteUpdateAsync(s => s.SetProperty(
                    x => x.Status, (int)ApprovalStatus.Expired),
                    cancellationToken);

            if (expired == 1 && state.WorkflowId is Guid expiredWorkflowId)
            {
                await db.Workflows.Where(x =>
                        x.Id == expiredWorkflowId &&
                        x.TenantId == state.TenantId &&
                        x.RequesterId == state.RequesterId &&
                        x.Status == WorkflowStatus.WaitingForApproval)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(x => x.Status, WorkflowStatus.Cancelled)
                        .SetProperty(x => x.UpdatedAtUtc,
                            x => x.UpdatedAtUtc > now ? x.UpdatedAtUtc : now),
                        cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
            return false;
        }

        var affected = await pending.Where(x =>
                x.CreatedAt <= now && x.ExpiresAt > now)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.ApproverId, approverId)
                .SetProperty(x => x.Status, approved
                    ? (int)ApprovalStatus.Approved
                    : (int)ApprovalStatus.Denied),
                cancellationToken);

        if (affected != 1)
            return false;

        Workflow? workflow = null;

        try
        {
            if (state.WorkflowId is Guid workflowId)
            {
                workflow = await db.Workflows.Include(x => x.Steps)
                    .SingleOrDefaultAsync(x =>
                        x.Id == workflowId &&
                        x.TenantId == state.TenantId &&
                        x.RequesterId == state.RequesterId,
                        cancellationToken);

                if (workflow is null ||
                    workflow.Status != WorkflowStatus.WaitingForApproval)
                    return false;

                if (approved)
                    workflow.ResumeAfterApproval(now);
                else
                    workflow.Reject(now);

                await db.SaveChangesAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
            return true;
        }
        finally
        {
            if (workflow is not null)
                db.Entry(workflow).State = EntityState.Detached;
        }
    }

    public async Task<bool> ConsumeAsync(
        Guid approvalId,
        ApprovalAction expectedAction,
        DateTimeOffset now,
        CancellationToken cancellationToken,
        Guid? workflowId = null)
    {
        ArgumentNullException.ThrowIfNull(expectedAction);

        now = now.ToUniversalTime();

        if (workflowId == Guid.Empty)
            return false;

        await using var transaction =
            await db.Database.BeginTransactionAsync(cancellationToken);

        if (workflowId.HasValue)
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                SELECT "Id" FROM agent_approvals
                WHERE "Id" = {approvalId}
                  AND "WorkflowId" = {workflowId.Value}
                  AND "TenantId" = {expectedAction.TenantId}
                  AND "RequesterId" = {expectedAction.RequesterId}
                FOR UPDATE
                """, cancellationToken);

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                SELECT id FROM workflows
                WHERE id = {workflowId.Value}
                  AND tenant_id = {expectedAction.TenantId}
                  AND requester_id = {expectedAction.RequesterId}
                FOR UPDATE
                """, cancellationToken);

            now = (await db.Database.SqlQueryRaw<DateTimeOffset>(
                """SELECT clock_timestamp() AS "Value" """)
                .ToListAsync(cancellationToken)).Single();
        }

        var approved = db.AgentApprovals.Where(x =>
            x.Id == approvalId &&
            x.Status == (int)ApprovalStatus.Approved &&
            x.WorkflowId == workflowId &&
            x.TenantId == expectedAction.TenantId &&
            x.RequesterId == expectedAction.RequesterId &&
            x.ToolName == expectedAction.ToolName &&
            x.PayloadDigest == expectedAction.PayloadDigest);

        if (workflowId.HasValue)
        {
            approved = approved.Where(x =>
                db.Workflows.Any(w =>
                    w.Id == workflowId.Value &&
                    w.TenantId == expectedAction.TenantId &&
                    w.RequesterId == expectedAction.RequesterId &&
                    w.Status == WorkflowStatus.Running &&
                    !w.Steps.Any(s => s.CompletedAtUtc == null)) &&
                !db.AgentApprovals.Any(other =>
                    other.WorkflowId == workflowId &&
                    other.Id != x.Id &&
                    other.CreatedAt >= x.CreatedAt));
        }

        await approved.Where(x => x.ExpiresAt <= now)
            .ExecuteUpdateAsync(s => s.SetProperty(
                x => x.Status, (int)ApprovalStatus.Expired),
                cancellationToken);

        var consumed = await approved.Where(x =>
                x.CreatedAt <= now && x.ExpiresAt > now)
            .ExecuteUpdateAsync(s => s.SetProperty(
                x => x.Status, (int)ApprovalStatus.Consumed),
                cancellationToken) == 1;

        await transaction.CommitAsync(cancellationToken);
        return consumed;
    }

    public async Task<bool> FinishAsync(
        Guid approvalId,
        Guid workflowId,
        ApprovalAction action,
        string outcome,
        CancellationToken cancellationToken)
    {
        var status = outcome switch
        {
            "succeeded" => "Succeeded",
            "tool_failed" => "Failed",
            _ => "Uncertain"
        };

        return await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE workflow_tool_executions
            SET status = {status},
                finished_at = clock_timestamp()
            WHERE approval_id = {approvalId}
              AND workflow_id = {workflowId}
              AND tenant_id = {action.TenantId}
              AND requester_id = {action.RequesterId}
              AND tool_name = {action.ToolName}
              AND payload_digest = {action.PayloadDigest}
              AND status = 'Executing'
            """, cancellationToken) == 1;
    }

    public async Task<IReadOnlyList<Guid>> FindAsync(
        Guid workflowId,
        string tenantId,
        string requesterId,
        CancellationToken cancellationToken)
    {
        if (workflowId == Guid.Empty ||
            string.IsNullOrWhiteSpace(tenantId) ||
            string.IsNullOrWhiteSpace(requesterId))
        {
            return Array.Empty<Guid>();
        }

        return await db.AgentApprovals
            .AsNoTracking()
            .Where(a =>
                a.WorkflowId == workflowId &&
                a.TenantId == tenantId &&
                a.RequesterId == requesterId &&
                db.Workflows.Any(w =>
                    w.Id == workflowId &&
                    w.TenantId == tenantId &&
                    w.RequesterId == requesterId))
            .OrderByDescending(a => a.CreatedAt)
            .ThenBy(a => a.Id)
            .Take(100)
            .Select(a => a.Id)
            .ToListAsync(cancellationToken);
    }
}
