using NexusAgent.Application.Agents;
using NexusAgent.Application.Workflows;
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

public sealed class E9DashboardCancellationHttpTests
{
    private const string ConnectionString =
        "Host=127.0.0.1;Port=15432;Database=nexusagent;" +
        "Username=nexusagent;Password=nexusagent_dev_only";

    private static NexusAgentDbContext Open() =>
        new(new DbContextOptionsBuilder<NexusAgentDbContext>()
            .UseNpgsql(ConnectionString, options => options.UseVector())
            .Options);

    [Fact]
    public async Task DashboardCancellationPersistsAndRejectsInvalidBindings()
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
        var marker = $"e93-cancel-{Guid.NewGuid():N}";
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

                var caller = new WorkflowAccess(tenant, requester);

                var fixtureStore = new PostgresAgentExecutionStore(db);

                var execution = await fixtureStore.CreateOrGetAsync(
                    workflowIds[i],
                    workflowIds[i],
                    caller,
                    TimeSpan.FromMinutes(2),
                    CancellationToken.None);

                Assert.Equal("Pending", execution.Status);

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
            start.Environment["Agents__EnableDevelopmentExecution"] = "true";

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

            string Execution(Guid workflow, Guid execution) =>
                $"/api/workflows/{workflow}/agents/executions/{execution}";

            var owner = new WorkflowAccess(
                "local-development", "local-developer");

            var store = new PostgresAgentExecutionStore(db);

            // Exercise both Pending and Running cancellation.
            var lease = await store.TryClaimAsync(
                workflowIds[1], owner, CancellationToken.None);

            Assert.NotNull(lease);

            for (var i = 0; i < 2; i++)
            {
                var id = workflowIds[i];
                var route = Execution(id, id);

                var before = await client.GetFromJsonAsync<JsonElement>(route);

                Assert.Equal(
                    i == 0 ? "Pending" : "Running",
                    before.GetProperty("status").GetString());

                using var mismatched = await client.PostAsync(
                    Execution(Guid.NewGuid(), id) + "/cancel", null);

                Assert.Equal(HttpStatusCode.NotFound, mismatched.StatusCode);

                using var cancelled = await client.PostAsync(
                    route + "/cancel", null);

                Assert.Equal(HttpStatusCode.NoContent, cancelled.StatusCode);

                var after = await client.GetFromJsonAsync<JsonElement>(route);

                Assert.Equal(
                    "Cancelled", after.GetProperty("status").GetString());

                Assert.Equal(
                    "Cancelled", after.GetProperty("failureCode").GetString());

                using var duplicate = await client.PostAsync(
                    route + "/cancel", null);

                Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
            }

            for (var i = 2; i < 4; i++)
            {
                var id = workflowIds[i];

                using var hidden = await client.GetAsync(Execution(id, id));

                Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);

                using var denied = await client.PostAsync(
                    Execution(id, id) + "/cancel", null);

                Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
            }

            await using var restarted = Open();

            var persistedStore = new PostgresAgentExecutionStore(restarted);

            for (var i = 0; i < 4; i++)
            {
                var caller = new WorkflowAccess(
                    i == 2 ? foreignTenant : "local-development",
                    i == 3 ? "foreign-requester" : "local-developer");

                var persisted = await persistedStore.GetAsync(
                    workflowIds[i], caller, CancellationToken.None);

                Assert.NotNull(persisted);

                Assert.Equal(
                    i < 2 ? "Cancelled" : "Pending",
                    persisted.Status);
            }

            Assert.Null(await persistedStore.TryClaimAsync(
                workflowIds[1], owner, CancellationToken.None));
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

                foreach (var id in workflowIds)
                {
                    await db.Database.ExecuteSqlInterpolatedAsync($"""
                        DELETE FROM agent_execution_checkpoints
                        WHERE "ExecutionId" = {id}
                        """);

                    await db.Database.ExecuteSqlInterpolatedAsync($"""
                        DELETE FROM agent_executions
                        WHERE "Id" = {id}
                        """);
                }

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