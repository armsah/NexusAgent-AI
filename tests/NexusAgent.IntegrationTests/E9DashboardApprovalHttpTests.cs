using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NexusAgent.Application.Approvals;
using NexusAgent.Domain.Workflows;
using NexusAgent.Infrastructure.Persistence;
using NexusAgent.Infrastructure.Persistence.Agents;
using Xunit;

namespace NexusAgent.IntegrationTests;

public sealed class E9DashboardApprovalHttpTests
{
    private const string ConnectionString =
        "Host=127.0.0.1;Port=15432;Database=nexusagent;" +
        "Username=nexusagent;Password=nexusagent_dev_only";

    private static NexusAgentDbContext Open() =>
        new(new DbContextOptionsBuilder<NexusAgentDbContext>()
            .UseNpgsql(ConnectionString, options => options.UseVector())
            .Options);

    [Fact]
    public async Task DashboardDecisionsPersistAndRejectUnauthorizedRequests()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);

        while (root is not null &&
               !File.Exists(Path.Combine(root.FullName, "NexusAgent.slnx")))
            root = root.Parent;

        Assert.NotNull(root);

        var apiRoot = Path.Combine(root.FullName, "src", "NexusAgent.Api");
        var apiDll = Path.Combine(
            apiRoot, "bin", "Release", "net10.0", "NexusAgent.Api.dll");

        Assert.True(File.Exists(apiDll), apiDll);

        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        var address = $"http://127.0.0.1:{port}";
        var marker = $"e93-http-{Guid.NewGuid():N}";
        var foreignTenant = $"{marker}-foreign";

        var workflowIds = new[]
        {
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()
        };

        var approvalIds = new[]
        {
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()
        };

        await using var db = Open();

        Process? host = null;

        try
        {
            for (var i = 0; i < workflowIds.Length; i++)
            {
                var tenant = i == 2 ? foreignTenant : "local-development";
                var requester = i == 3 ? "foreign-requester" : "local-developer";

                var workflow = Workflow.Create(
                    workflowIds[i], requester, tenant, marker,
                    DateTimeOffset.UtcNow.AddMinutes(-1));

                db.Workflows.Add(workflow);
                await db.SaveChangesAsync();

                workflow.Start(DateTimeOffset.UtcNow);
                await db.SaveChangesAsync();
                db.ChangeTracker.Clear();

                var now = DateTimeOffset.UtcNow;

                await new PostgresApprovalStore(db).CreateAsync(
                    new ApprovalRequest(
                        approvalIds[i],
                        new ApprovalAction(
                            tenant, requester,
                            "e93-acceptance-tool", new string('A', 64)),
                        ActionRisk.High,
                        ApprovalStatus.Pending,
                        null,
                        now,
                        now.AddMinutes(10),
                        workflowIds[i]),
                    CancellationToken.None);

                db.ChangeTracker.Clear();
            }

            var start = new ProcessStartInfo("dotnet")
            {
                WorkingDirectory = apiRoot,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            start.ArgumentList.Add(apiDll);
            start.Environment["ASPNETCORE_ENVIRONMENT"] = "Development";
            start.Environment["DOTNET_ENVIRONMENT"] = "Development";
            start.Environment["ASPNETCORE_URLS"] = address;
            start.Environment["DashboardApprovals__Enabled"] = "true";
            start.Environment["Agents__EnableDevelopmentExecution"] = "false";

            start.Environment["ConnectionStrings__NexusAgent"] = ConnectionString;
            host = Process.Start(start);
            Assert.NotNull(host);

            using var client = new HttpClient
            {
                BaseAddress = new Uri(address),
                Timeout = TimeSpan.FromSeconds(10)
            };

            var ready = false;

            for (var attempt = 0; attempt < 60; attempt++)
            {
                Assert.False(host.HasExited, "API exited during startup.");

                try
                {
                    using var response = await client.GetAsync(
                        "/api/dashboard/approval-capability");

                    if (response.IsSuccessStatusCode)
                    {
                        var capability = await response.Content
                            .ReadFromJsonAsync<JsonElement>();

                        ready = capability.GetProperty("enabled").GetBoolean();

                        if (ready)
                            break;
                    }
                }
                catch (HttpRequestException)
                {
                }

                await Task.Delay(500);
            }

            Assert.True(ready, "Approval capability did not become ready.");

            string Approval(int i) =>
                $"/api/dashboard/approvals/{approvalIds[i]}";

            string Discovery(int i) =>
                $"/api/dashboard/workflows/{workflowIds[i]}/approvals";

            for (var i = 0; i < 2; i++)
            {
                var discovered = await client.GetFromJsonAsync<JsonElement>(
                    Discovery(i));

                Assert.Equal(1, discovered.GetArrayLength());

                Assert.Equal(
                    approvalIds[i],
                    discovered[0].GetProperty("approvalId").GetGuid());

                var pending = await client.GetFromJsonAsync<JsonElement>(
                    Approval(i));

                Assert.Equal(
                    "Pending", pending.GetProperty("status").GetString());

                Assert.True(pending.GetProperty("canDecide").GetBoolean());

                using var crossOrigin = new HttpRequestMessage(
                    HttpMethod.Post, Approval(i) + "/decision")
                {
                    Content = JsonContent.Create(new { approved = true })
                };

                crossOrigin.Headers.Add("Origin", "https://invalid.example");

                using var forbidden = await client.SendAsync(crossOrigin);

                Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

                using var missing = await client.PostAsJsonAsync(
                    Approval(i) + "/decision", new { });

                Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);

                var approve = i == 0;
                var expected = approve ? "Approved" : "Denied";

                using var decision = await client.PostAsJsonAsync(
                    Approval(i) + "/decision", new { approved = approve });

                Assert.Equal(HttpStatusCode.OK, decision.StatusCode);

                var result = await decision.Content
                    .ReadFromJsonAsync<JsonElement>();

                Assert.Equal(expected, result.GetProperty("status").GetString());

                Assert.Equal(
                    "local-dashboard-approver",
                    result.GetProperty("approverId").GetString());

                Assert.False(result.GetProperty("canDecide").GetBoolean());

                using var duplicate = await client.PostAsJsonAsync(
                    Approval(i) + "/decision", new { approved = !approve });

                Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

                var recovered = await client.GetFromJsonAsync<JsonElement>(
                    Approval(i));

                Assert.Equal(
                    expected, recovered.GetProperty("status").GetString());
            }

            for (var i = 2; i < 4; i++)
            {
                var discovered = await client.GetFromJsonAsync<JsonElement>(
                    Discovery(i));

                Assert.Equal(0, discovered.GetArrayLength());

                using var hidden = await client.GetAsync(Approval(i));

                Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);

                using var denied = await client.PostAsJsonAsync(
                    Approval(i) + "/decision", new { approved = true });

                Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
            }

            // Independent database context verifies durable decisions.
            await using var restarted = Open();
            var store = new PostgresApprovalStore(restarted);

            for (var i = 0; i < approvalIds.Length; i++)
            {
                var persisted = await store.GetAsync(
                    approvalIds[i], CancellationToken.None);

                Assert.NotNull(persisted);

                var expected = i switch
                {
                    0 => ApprovalStatus.Approved,
                    1 => ApprovalStatus.Denied,
                    _ => ApprovalStatus.Pending
                };

                Assert.Equal(expected, persisted.Status);
                Assert.Equal(workflowIds[i], persisted.WorkflowId);

                Assert.Equal(
                    i < 2 ? "local-dashboard-approver" : null,
                    persisted.ApproverId);
            }
        }
        finally
        {
            try
            {
                if (host is not null && !host.HasExited)
                {
                    host.Kill(entireProcessTree: true);
                    await host.WaitForExitAsync();
                }
            }
            finally
            {
                host?.Dispose();
                db.ChangeTracker.Clear();

                await db.AgentApprovals
                    .Where(x => approvalIds.Contains(x.Id))
                    .ExecuteDeleteAsync();

                await db.Workflows
                    .Where(x => workflowIds.Contains(x.Id) &&
                                x.Request == marker)
                    .ExecuteDeleteAsync();

                foreach (var id in workflowIds)
                {
                    await db.Database.ExecuteSqlInterpolatedAsync($"""
                        DELETE FROM kafka_workflow_events
                        WHERE workflow_id = {id}
                        """);
                }

                Assert.False(await db.AgentApprovals.AnyAsync(
                    x => approvalIds.Contains(x.Id)));

                Assert.False(await db.Workflows.AnyAsync(
                    x => workflowIds.Contains(x.Id)));
            }
        }
    }
}