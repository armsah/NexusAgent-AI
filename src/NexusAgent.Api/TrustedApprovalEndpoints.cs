using NexusAgent.Api.Identity;
using NexusAgent.Application.Approvals;

namespace NexusAgent.Api;

public static class TrustedApprovalEndpoints
{
    private static bool Visible(
        ApprovalRequest? approval,
        ResourceRequestIdentity identity)
    {
        return approval is not null
            && approval.WorkflowId.HasValue
            && string.Equals(
                approval.Action.TenantId,
                identity.TenantId,
                StringComparison.Ordinal);
    }

    private static object Project(
        ApprovalRequest approval,
        ResourceRequestIdentity identity)
    {
        var expired =
            approval.ExpiresAt <= DateTimeOffset.UtcNow;

        var status = expired &&
            approval.Status == ApprovalStatus.Pending
                ? ApprovalStatus.Expired
                : approval.Status;

        return new
        {
            approval.ApprovalId,
            approval.WorkflowId,
            approval.Action.TenantId,
            approval.Action.RequesterId,
            approval.Action.ToolName,
            approval.Action.PayloadDigest,
            Risk = approval.Risk.ToString(),
            Status = status.ToString(),
            approval.ApproverId,
            approval.CreatedAt,
            approval.ExpiresAt,
            CanDecide =
                status == ApprovalStatus.Pending
                && !expired
                && !string.Equals(
                    approval.Action.RequesterId,
                    identity.RequesterId,
                    StringComparison.Ordinal)
        };
    }

    public static void MapTrustedApprovalEndpoints(
        this WebApplication app)
    {
        var approvals = app.MapGroup("/api/approvals")
            .RequireAuthorization(
                TrustedAuthenticationExtensions.ApproverPolicy);

        approvals.MapGet(
            "/{id:guid}",
            async (
                Guid id,
                ResourceRequestIdentity identity,
                IApprovalStore store,
                CancellationToken cancellationToken) =>
            {
                var approval = await store.GetAsync(
                    id, cancellationToken);

                return Visible(approval, identity)
                    ? Results.Ok(Project(approval!, identity))
                    : Results.NotFound();
            });

        approvals.MapPost(
            "/{id:guid}/decision",
            async (
                Guid id,
                DashboardDecision decision,
                ResourceRequestIdentity identity,
                IApprovalStore store,
                ApprovalService service,
                CancellationToken cancellationToken) =>
            {
                if (decision.Approved is null)
                    return Results.BadRequest();

                var approval = await store.GetAsync(
                    id, cancellationToken);

                if (!Visible(approval, identity))
                    return Results.NotFound();

                if (string.Equals(
                    approval!.Action.RequesterId,
                    identity.RequesterId,
                    StringComparison.Ordinal))
                    return Results.StatusCode(403);

                if (approval.Status != ApprovalStatus.Pending
                    || approval.ExpiresAt <= DateTimeOffset.UtcNow)
                    return Results.Conflict();

                var accepted = await service.DecideAsync(
                    new ApprovalDecision(
                        id,
                        identity.RequesterId,
                        decision.Approved.Value,
                        identity.TenantId),
                    cancellationToken);

                if (!accepted)
                    return Results.Conflict();

                var updated = await store.GetAsync(
                    id, cancellationToken);

                return Visible(updated, identity)
                    ? Results.Ok(Project(updated!, identity))
                    : Results.NotFound();
            });
    }
}