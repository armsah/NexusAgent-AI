using System.Net;
using System.Text.Json.Serialization;
using NexusAgent.Application.Approvals;

namespace NexusAgent.Api;

public static class DashboardApprovalEndpoints
{
    private const string Tenant = "local-development";
    private const string Approver = "local-dashboard-approver";

    private static bool Enabled(HttpContext context)
    {
        var environment = context.RequestServices
            .GetRequiredService<IWebHostEnvironment>();

        var configuration = context.RequestServices
            .GetRequiredService<IConfiguration>();

        var remote = context.Connection.RemoteIpAddress;
        var local = context.Connection.LocalIpAddress;

        return environment.IsDevelopment()
            && configuration.GetValue<bool>(
                "DashboardApprovals:Enabled")
            && remote is not null
            && local is not null
            && IPAddress.IsLoopback(remote)
            && IPAddress.IsLoopback(local);
    }

    private static bool Visible(ApprovalRequest? approval)
    {
        return approval is not null
            && approval.WorkflowId.HasValue
            && string.Equals(
                approval.Action.TenantId,
                Tenant,
                StringComparison.Ordinal)
            && string.Equals(
                approval.Action.RequesterId,
                "local-developer",
                StringComparison.Ordinal);
    }

    private static object Project(ApprovalRequest approval)
    {
        var expired = approval.ExpiresAt <= DateTimeOffset.UtcNow;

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
            CanDecide = status == ApprovalStatus.Pending
                && !expired
                && approval.Action.RequesterId != Approver
        };
    }

    public static void MapDashboardApprovalEndpoints(
        this WebApplication app)
    {
        app.MapGet("/api/dashboard/approval-capability",
            (HttpContext context) =>
                Results.Ok(new { enabled = Enabled(context) }));

        app.MapGet(
            "/api/dashboard/workflows/{workflowId:guid}/approvals",
            async (
                Guid workflowId,
                HttpContext context,
                IWorkflowApprovalDiscovery discovery,
                IApprovalStore store,
                CancellationToken cancellationToken) =>
            {
                context.Response.Headers.CacheControl = "no-store";

                if (!Enabled(context))
                    return Results.NotFound();

                var ids = await discovery.FindAsync(
                    workflowId,
                    Tenant,
                    "local-developer",
                    cancellationToken);

                var approvals = new List<object>();

                foreach (var id in ids)
                {
                    var approval = await store.GetAsync(
                        id, cancellationToken);

                    if (Visible(approval) &&
                        approval!.WorkflowId == workflowId)
                    {
                        approvals.Add(Project(approval));
                    }
                }

                return Results.Ok(approvals);
            });

        app.MapGet("/api/dashboard/approvals/{id:guid}",
            async (
                Guid id,
                HttpContext context,
                IApprovalStore store,
                CancellationToken cancellationToken) =>
            {
                context.Response.Headers.CacheControl = "no-store";

                if (!Enabled(context))
                    return Results.NotFound();

                var approval = await store.GetAsync(
                    id, cancellationToken);

                if (!Visible(approval))
                    return Results.NotFound();

                return Results.Ok(Project(approval!));
            });

        app.MapPost("/api/dashboard/approvals/{id:guid}/decision",
            async (
                Guid id,
                DashboardDecision decision,
                HttpContext context,
                IApprovalStore store,
                ApprovalService service,
                CancellationToken cancellationToken) =>
            {
                context.Response.Headers.CacheControl = "no-store";

                if (!Enabled(context))
                    return Results.NotFound();

                // Reject cross-origin browser submissions.
                if (context.Request.Headers.TryGetValue(
                        "Sec-Fetch-Site", out var fetchSite)
                    && fetchSite.ToString() != "same-origin")
                    return Results.StatusCode(403);

                if (context.Request.Headers.TryGetValue(
                        "Origin", out var origin)
                    && origin.ToString() != "http://127.0.0.1:4200")
                    return Results.StatusCode(403);

                if (decision.Approved is null)
                    return Results.BadRequest();

                var approval = await store.GetAsync(
                    id, cancellationToken);

                if (!Visible(approval))
                    return Results.NotFound();

                if (approval!.Status != ApprovalStatus.Pending
                    || approval.ExpiresAt <= DateTimeOffset.UtcNow
                    || approval.Action.RequesterId == Approver)
                    return Results.Conflict();

                var accepted = await service.DecideAsync(
                    new ApprovalDecision(
                        id,
                        Approver,
                        decision.Approved.Value,
                        Tenant),
                    cancellationToken);

                if (!accepted)
                    return Results.Conflict();

                var updated = await store.GetAsync(
                    id, cancellationToken);

                return Visible(updated)
                    ? Results.Ok(Project(updated!))
                    : Results.NotFound();
            });
    }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DashboardDecision(bool? Approved);