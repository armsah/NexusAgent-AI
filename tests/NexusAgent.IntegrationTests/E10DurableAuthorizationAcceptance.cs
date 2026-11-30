using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NexusAgent.Application.Agents;
using NexusAgent.Application.Approvals;
using NexusAgent.Application.Workflows;
using NexusAgent.Domain.Workflows;
using NexusAgent.Infrastructure.Persistence;
using NexusAgent.Infrastructure.Persistence.Agents;
using Xunit;

namespace NexusAgent.IntegrationTests;

internal static class E10DurableAuthorizationAcceptance
{
    public static async Task RunAsync(
        HttpClient client,
        string connectionString,
        string tenant,
        string requester,
        string executorToken,
        string foreignTenantExecutorToken,
        string foreignRequesterExecutorToken,
        string approverToken,
        string foreignApproverToken,
        string selfApproverToken,
        string ordinaryToken)
    {
        NexusAgentDbContext Open() =>
            new(new DbContextOptionsBuilder<NexusAgentDbContext>()
                .UseNpgsql(
                    connectionString,
                    options => options.UseVector())
                .Options);

        var marker = $"e103-durable-{Guid.NewGuid():N}";

        var workflows = Enumerable.Range(0, 5)
            .Select(_ => Guid.NewGuid())
            .ToArray();

        var approvals = Enumerable.Range(0, 3)
            .Select(_ => Guid.NewGuid())
            .ToArray();

        var owner = new WorkflowAccess(tenant, requester);

        await using var db = Open();

        async Task<HttpResponseMessage> Send(
            HttpMethod method,
            string route,
            string token,
            object? body = null)
        {
            using var request =
                new HttpRequestMessage(method, route);

            request.Headers.Authorization =
                new AuthenticationHeaderValue("Bearer", token);

            // Untrusted identity headers must not influence decisions.
            request.Headers.TryAddWithoutValidation(
                "X-Tenant-Id", tenant + "-forged");

            request.Headers.TryAddWithoutValidation(
                "X-Requester-Id", "forged-requester");

            request.Headers.TryAddWithoutValidation(
                "X-Approver-Id", "forged-approver");

            if (body is not null)
                request.Content = JsonContent.Create(body);

            return await client.SendAsync(request);
        }

        async Task Expect(
            HttpStatusCode expected,
            HttpMethod method,
            string route,
            string token,
            object? body = null)
        {
            using var response =
                await Send(method, route, token, body);

            Assert.Equal(expected, response.StatusCode);
        }

        string Execution(int i) =>
            $"/api/workflows/{workflows[i]}/agents/executions/{workflows[i]}";

        string Execute(int i) =>
            $"/api/workflows/{workflows[i]}/agents/execute";

        string Approval(int i) =>
            $"/api/approvals/{approvals[i]}";

        string Discovery(int i) =>
            $"/api/approvals/workflows/{workflows[i + 2]}";

        try
        {
            for (var i = 0; i < workflows.Length; i++)
            {
                var workflow = Workflow.Create(
                    workflows[i],
                    requester,
                    tenant,
                    marker,
                    DateTimeOffset.UtcNow.AddMinutes(-1));

                db.Workflows.Add(workflow);
                await db.SaveChangesAsync();

                workflow.Start(DateTimeOffset.UtcNow);
                await db.SaveChangesAsync();

                db.ChangeTracker.Clear();
            }

            var executionStore =
                new PostgresAgentExecutionStore(db);

            for (var i = 0; i < 2; i++)
            {
                var execution =
                    await executionStore.CreateOrGetAsync(
                        workflows[i],
                        workflows[i],
                        owner,
                        TimeSpan.FromMinutes(3),
                        CancellationToken.None);

                Assert.Equal("Pending", execution.Status);

                db.ChangeTracker.Clear();
            }

            // A held lease permits testing the real execution endpoint
            // without bypassing the verifier or invoking a paid model.
            var lease = await executionStore.TryClaimAsync(
                workflows[1],
                owner,
                CancellationToken.None);

            Assert.NotNull(lease);

            db.ChangeTracker.Clear();

            await Expect(
                HttpStatusCode.Accepted,
                HttpMethod.Post,
                Execute(1),
                executorToken);

            // Both a foreign tenant and a foreign requester must be
            // unable to execute, inspect or cancel owner resources.
            foreach (var token in new[]
            {
                foreignTenantExecutorToken,
                foreignRequesterExecutorToken
            })
            {
                await Expect(
                    HttpStatusCode.NotFound,
                    HttpMethod.Post,
                    Execute(1),
                    token);

                await Expect(
                    HttpStatusCode.NotFound,
                    HttpMethod.Get,
                    Execution(1),
                    token);

                await Expect(
                    HttpStatusCode.NotFound,
                    HttpMethod.Post,
                    Execution(1) + "/cancel",
                    token);
            }

            await Expect(
                HttpStatusCode.Forbidden,
                HttpMethod.Post,
                Execute(1),
                ordinaryToken);

            await Expect(
                HttpStatusCode.Forbidden,
                HttpMethod.Post,
                Execute(1),
                approverToken);

            await Expect(
                HttpStatusCode.NotFound,
                HttpMethod.Post,
                $"/api/workflows/{Guid.NewGuid()}/agents/executions/{workflows[1]}/cancel",
                executorToken);

            for (var i = 0; i < 2; i++)
            {
                using var before = await Send(
                    HttpMethod.Get,
                    Execution(i),
                    executorToken);

                Assert.Equal(HttpStatusCode.OK, before.StatusCode);

                var state = await before.Content
                    .ReadFromJsonAsync<JsonElement>();

                Assert.Equal(
                    i == 0 ? "Pending" : "Running",
                    state.GetProperty("status").GetString());

                await Expect(
                    HttpStatusCode.NoContent,
                    HttpMethod.Post,
                    Execution(i) + "/cancel",
                    executorToken);

                await Expect(
                    HttpStatusCode.Conflict,
                    HttpMethod.Post,
                    Execution(i) + "/cancel",
                    executorToken);
            }

            // Persist real approval requests through the existing
            // approval store and its workflow transition rules.
            for (var i = 0; i < approvals.Length; i++)
            {
                var now = DateTimeOffset.UtcNow;

                await new PostgresApprovalStore(db).CreateAsync(
                    new ApprovalRequest(
                        approvals[i],
                        new ApprovalAction(
                            tenant,
                            requester,
                            "e103-acceptance-tool",
                            new string('A', 64)),
                        ActionRisk.High,
                        ApprovalStatus.Pending,
                        null,
                        now,
                        now.AddMinutes(10),
                        workflows[i + 2]),
                    CancellationToken.None);

                db.ChangeTracker.Clear();
            }

            for (var i = 0; i < approvals.Length; i++)
            {
                using var discovered = await Send(
                    HttpMethod.Get,
                    Discovery(i),
                    approverToken);

                Assert.Equal(
                    HttpStatusCode.OK,
                    discovered.StatusCode);

                var items = await discovered.Content
                    .ReadFromJsonAsync<JsonElement>();

                Assert.Equal(1, items.GetArrayLength());

                Assert.Equal(
                    approvals[i],
                    items[0].GetProperty("approvalId").GetGuid());

                Assert.True(
                    items[0].GetProperty("canDecide").GetBoolean());

                await Expect(
                    HttpStatusCode.NotFound,
                    HttpMethod.Get,
                    Discovery(i),
                    foreignApproverToken);

                await Expect(
                    HttpStatusCode.NotFound,
                    HttpMethod.Get,
                    Approval(i),
                    foreignApproverToken);

                await Expect(
                    HttpStatusCode.NotFound,
                    HttpMethod.Post,
                    Approval(i) + "/decision",
                    foreignApproverToken,
                    new { approved = true });

                await Expect(
                    HttpStatusCode.Forbidden,
                    HttpMethod.Post,
                    Approval(i) + "/decision",
                    executorToken,
                    new { approved = true });

                await Expect(
                    HttpStatusCode.Forbidden,
                    HttpMethod.Get,
                    Discovery(i),
                    ordinaryToken);

                // A requester holding the approver role still cannot
                // approve or deny their own action.
                foreach (var decision in new[] { true, false })
                {
                    await Expect(
                        HttpStatusCode.Forbidden,
                        HttpMethod.Post,
                        Approval(i) + "/decision",
                        selfApproverToken,
                        new { approved = decision });
                }

                await Expect(
                    HttpStatusCode.BadRequest,
                    HttpMethod.Post,
                    Approval(i) + "/decision",
                    approverToken,
                    new
                    {
                        approved = true,
                        approverId = "forged-approver"
                    });

                await Expect(
                    HttpStatusCode.BadRequest,
                    HttpMethod.Post,
                    Approval(i) + "/decision",
                    approverToken,
                    new { });

                if (i == 2)
                    continue;

                var approve = i == 0;

                using var accepted = await Send(
                    HttpMethod.Post,
                    Approval(i) + "/decision",
                    approverToken,
                    new { approved = approve });

                Assert.Equal(
                    HttpStatusCode.OK,
                    accepted.StatusCode);

                var result = await accepted.Content
                    .ReadFromJsonAsync<JsonElement>();

                Assert.Equal(
                    approve ? "Approved" : "Denied",
                    result.GetProperty("status").GetString());

                Assert.Equal(
                    "e103-trusted-approver",
                    result.GetProperty("approverId").GetString());

                Assert.False(
                    result.GetProperty("canDecide").GetBoolean());

                await Expect(
                    HttpStatusCode.Conflict,
                    HttpMethod.Post,
                    Approval(i) + "/decision",
                    approverToken,
                    new { approved = !approve });
            }

            // Independent database context verifies durable state.
            await using var restarted = Open();

            var persistedExecutions =
                new PostgresAgentExecutionStore(restarted);

            for (var i = 0; i < 2; i++)
            {
                var state = await persistedExecutions.GetAsync(
                    workflows[i],
                    owner,
                    CancellationToken.None);

                Assert.NotNull(state);
                Assert.Equal("Cancelled", state.Status);
                Assert.Equal("Cancelled", state.FailureCode);

                Assert.Null(
                    await persistedExecutions.TryClaimAsync(
                        workflows[i],
                        owner,
                        CancellationToken.None));
            }

            var persistedApprovals =
                new PostgresApprovalStore(restarted);

            for (var i = 0; i < approvals.Length; i++)
            {
                var state = await persistedApprovals.GetAsync(
                    approvals[i],
                    CancellationToken.None);

                Assert.NotNull(state);

                Assert.Equal(
                    i switch
                    {
                        0 => ApprovalStatus.Approved,
                        1 => ApprovalStatus.Denied,
                        _ => ApprovalStatus.Pending
                    },
                    state.Status);

                Assert.Equal(workflows[i + 2], state.WorkflowId);
                Assert.Equal(tenant, state.Action.TenantId);
                Assert.Equal(requester, state.Action.RequesterId);

                Assert.Equal(
                    i < 2 ? "e103-trusted-approver" : null,
                    state.ApproverId);
            }
        }
        finally
        {
            db.ChangeTracker.Clear();

            foreach (var id in workflows)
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
                .Where(x => approvals.Contains(x.Id))
                .ExecuteDeleteAsync();

            await db.Workflows
                .Where(x => workflows.Contains(x.Id) &&
                            x.Request == marker)
                .ExecuteDeleteAsync();

            foreach (var id in workflows)
            {
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    DELETE FROM kafka_workflow_events
                    WHERE workflow_id = {id}
                    """);
            }

            Assert.False(await db.AgentApprovals.AnyAsync(
                x => approvals.Contains(x.Id)));

            Assert.False(await db.Workflows.AnyAsync(
                x => workflows.Contains(x.Id)));
        }
    }
}