using Microsoft.EntityFrameworkCore;
using NexusAgent.Application.Agents;
using NexusAgent.Application.Workflows;
using NexusAgent.Domain.Workflows;
using NexusAgent.Infrastructure.Authorization;
using NexusAgent.Infrastructure.Persistence;
using NexusAgent.Infrastructure.Persistence.Agents;

namespace NexusAgent.IntegrationTests;

public sealed class E10AgentRecoveryAuthorizationTests
{
    private const string ConnectionString =
        "Host=127.0.0.1;Port=15432;Database=nexusagent;" +
        "Username=nexusagent;Password=nexusagent_dev_only";

    private const string Input = "Authenticated recovery acceptance.";

    private static NexusAgentDbContext Open() =>
        new(new DbContextOptionsBuilder<NexusAgentDbContext>()
            .UseNpgsql(ConnectionString, options => options.UseVector())
            .Options);

    private static async Task WithWorkflow(
        Func<Guid, WorkflowAccess, Task> test)
    {
        var workflowId = Guid.NewGuid();

        var caller = new WorkflowAccess(
            "e103-" + Guid.NewGuid().ToString("N"),
            "authenticated-owner");

        await using var db = Open();

        try
        {
            db.Workflows.Add(Workflow.Create(
                workflowId,
                caller.RequesterId,
                caller.TenantId,
                Input,
                DateTimeOffset.UtcNow));

            await db.SaveChangesAsync();

            await test(workflowId, caller);
        }
        finally
        {
            db.ChangeTracker.Clear();

            await db.Workflows
                .Where(x => x.Id == workflowId)
                .ExecuteDeleteAsync();

            Assert.False(await db.AgentExecutions.AnyAsync(
                x => x.WorkflowId == workflowId));

            Assert.False(await db
                .Set<AgentExecutionAuthorizationGrant>()
                .AnyAsync(x => x.WorkflowId == workflowId));
        }
    }

    [Fact]
    public Task AuthenticatedAdmissionPersistsBoundGrant() =>
        WithWorkflow(async (workflowId, caller) =>
        {
            var executionId = Guid.NewGuid();

            await using (var db = Open())
            {
                var store = new PostgresAgentExecutionStore(db);

                await store.AdmitAuthenticatedAsync(
                    executionId,
                    workflowId,
                    caller,
                    Input,
                    TimeSpan.FromMinutes(5),
                    default);
            }

            await using var restarted = Open();

            var execution = await restarted.AgentExecutions
                .AsNoTracking()
                .SingleAsync(x => x.Id == executionId);

            var grant = await restarted
                .Set<AgentExecutionAuthorizationGrant>()
                .AsNoTracking()
                .SingleAsync(x => x.ExecutionId == executionId);

            Assert.Equal(workflowId, grant.WorkflowId);
            Assert.Equal(caller.TenantId, grant.TenantId);
            Assert.Equal(caller.RequesterId, grant.RequesterId);
            Assert.Equal("agent-plan:resume", grant.Scope);
            Assert.Equal(execution.DeadlineAt, grant.ExpiresAt);

            Assert.Equal(
                AgentExecutionAuthorizationValidator
                    .ComputeInputDigest(Input),
                grant.InputDigest);

            Assert.True(
                AgentExecutionAuthorizationValidator.IsAuthorized(
                    grant,
                    executionId,
                    workflowId,
                    caller.TenantId,
                    caller.RequesterId,
                    Input,
                    execution.DeadlineAt,
                    DateTimeOffset.UtcNow));
        });

    [Fact]
    public Task RepeatedAdmissionCannotRenewGrant() =>
        WithWorkflow(async (workflowId, caller) =>
        {
            var executionId = Guid.NewGuid();

            await using var db = Open();

            var store = new PostgresAgentExecutionStore(db);

            var first = await store.AdmitAuthenticatedAsync(
                executionId, workflowId, caller, Input,
                TimeSpan.FromMinutes(2), default);

            var original = await db
                .Set<AgentExecutionAuthorizationGrant>()
                .AsNoTracking()
                .SingleAsync(x => x.ExecutionId == executionId);

            var repeated = await store.AdmitAuthenticatedAsync(
                executionId, workflowId, caller, Input,
                TimeSpan.FromMinutes(5), default);

            var persisted = await db
                .Set<AgentExecutionAuthorizationGrant>()
                .AsNoTracking()
                .SingleAsync(x => x.ExecutionId == executionId);

            Assert.Equal(first.DeadlineAt, repeated.DeadlineAt);
            Assert.Equal(original.AuthorizedAt, persisted.AuthorizedAt);
            Assert.Equal(original.ExpiresAt, persisted.ExpiresAt);
            Assert.Equal(original.InputDigest, persisted.InputDigest);
        });

    [Fact]
    public Task HistoricalExecutionDoesNotReceiveRecoveryGrant() =>
        WithWorkflow(async (workflowId, caller) =>
        {
            var executionId = Guid.NewGuid();

            await using var db = Open();

            var store = new PostgresAgentExecutionStore(db);

            await store.CreateOrGetAsync(
                executionId, workflowId, caller,
                TimeSpan.FromMinutes(5), default);

            await store.AdmitAuthenticatedAsync(
                executionId, workflowId, caller, Input,
                TimeSpan.FromMinutes(5), default);

            Assert.False(await db
                .Set<AgentExecutionAuthorizationGrant>()
                .AnyAsync(x => x.ExecutionId == executionId));
        });

    [Fact]
    public Task MismatchedInputCannotCreateExecutionOrGrant() =>
        WithWorkflow(async (workflowId, caller) =>
        {
            var executionId = Guid.NewGuid();

            await using var db = Open();

            var store = new PostgresAgentExecutionStore(db);

            await Assert.ThrowsAsync<UnauthorizedAccessException>(
                () => store.AdmitAuthenticatedAsync(
                    executionId, workflowId, caller,
                    "Modified unauthorized input.",
                    TimeSpan.FromMinutes(5), default));

            Assert.False(await db.AgentExecutions.AnyAsync(
                x => x.Id == executionId));

            Assert.False(await db
                .Set<AgentExecutionAuthorizationGrant>()
                .AnyAsync(x => x.ExecutionId == executionId));
        });

    [Fact]
    public Task ForeignIdentitiesCannotCreateExecutionOrGrant() =>
        WithWorkflow(async (workflowId, caller) =>
        {
            await using var db = Open();

            var store = new PostgresAgentExecutionStore(db);

            var foreignCallers = new[]
            {
                new WorkflowAccess(
                    caller.TenantId, "foreign-requester"),

                new WorkflowAccess(
                    "foreign-tenant", caller.RequesterId)
            };

            foreach (var foreign in foreignCallers)
            {
                var executionId = Guid.NewGuid();

                await Assert.ThrowsAsync<UnauthorizedAccessException>(
                    () => store.AdmitAuthenticatedAsync(
                        executionId, workflowId, foreign, Input,
                        TimeSpan.FromMinutes(5), default));

                Assert.False(await db.AgentExecutions.AnyAsync(
                    x => x.Id == executionId));

                Assert.False(await db
                    .Set<AgentExecutionAuthorizationGrant>()
                    .AnyAsync(x => x.ExecutionId == executionId));
            }
        });

    [Fact]
    public Task ConcurrentAdmissionCreatesExactlyOneGrant() =>
        WithWorkflow(async (workflowId, caller) =>
        {
            var executionId = Guid.NewGuid();

            async Task<DurableAgentExecution> Admit()
            {
                await using var db = Open();

                return await new PostgresAgentExecutionStore(db)
                    .AdmitAuthenticatedAsync(
                        executionId, workflowId, caller, Input,
                        TimeSpan.FromMinutes(5), default);
            }

            var results = await Task.WhenAll(
                Enumerable.Range(0, 8).Select(_ => Admit()));

            Assert.Single(results.Select(x => x.DeadlineAt).Distinct());

            await using var verification = Open();

            Assert.Equal(1, await verification.AgentExecutions
                .CountAsync(x => x.Id == executionId));

            Assert.Equal(1, await verification
                .Set<AgentExecutionAuthorizationGrant>()
                .CountAsync(x => x.ExecutionId == executionId));
        });

    [Fact]
    public Task CancellationPreservesGrantWithoutRenewingIt() =>
        WithWorkflow(async (workflowId, caller) =>
        {
            var executionId = Guid.NewGuid();

            await using var db = Open();

            var store = new PostgresAgentExecutionStore(db);

            var state = await store.AdmitAuthenticatedAsync(
                executionId, workflowId, caller, Input,
                TimeSpan.FromMinutes(5), default);

            Assert.True(await store.CancelAsync(
                executionId, caller, default));

            Assert.Null(await store.TryClaimAsync(
                executionId, caller, default));

            var grant = await db
                .Set<AgentExecutionAuthorizationGrant>()
                .AsNoTracking()
                .SingleAsync(x => x.ExecutionId == executionId);

            Assert.Equal(state.DeadlineAt, grant.ExpiresAt);

            var repeated = await store.AdmitAuthenticatedAsync(
                executionId, workflowId, caller, Input,
                TimeSpan.FromMinutes(5), default);

            Assert.Equal("Cancelled", repeated.Status);
            Assert.Equal(state.DeadlineAt, repeated.DeadlineAt);
        });

    [Theory]
    [InlineData("execution")]
    [InlineData("workflow")]
    [InlineData("tenant")]
    [InlineData("requester")]
    [InlineData("input")]
    [InlineData("deadline")]
    [InlineData("expired")]
    [InlineData("missing")]
    public void InvalidRecoveryBindingIsRejected(string mismatch)
    {
        var now = DateTimeOffset.UtcNow;
        var deadline = now.AddMinutes(5);
        var executionId = Guid.NewGuid();
        var workflowId = Guid.NewGuid();

        var grant = new AgentExecutionAuthorizationGrant
        {
            ExecutionId = executionId,
            WorkflowId = workflowId,
            TenantId = "tenant",
            RequesterId = "requester",
            Scope = AgentExecutionAuthorizationGrant.RecoveryScope,
            InputDigest = AgentExecutionAuthorizationValidator
                .ComputeInputDigest(Input),
            AuthorizedAt = now,
            ExpiresAt = deadline
        };

        Assert.False(
            AgentExecutionAuthorizationValidator.IsAuthorized(
                mismatch == "missing" ? null : grant,
                mismatch == "execution" ? Guid.NewGuid() : executionId,
                mismatch == "workflow" ? Guid.NewGuid() : workflowId,
                mismatch == "tenant" ? "foreign" : "tenant",
                mismatch == "requester" ? "foreign" : "requester",
                mismatch == "input" ? "Modified input." : Input,
                mismatch == "deadline" ? deadline.AddSeconds(1) : deadline,
                mismatch == "expired" ? deadline : now));
    }

    private static async Task<AgentExecutionLease?> ClaimRecovery(
        PostgresAgentExecutionStore store,
        Guid executionId,
        WorkflowAccess caller)
    {
        var method = typeof(PostgresAgentExecutionStore).GetMethod(
            "TryClaimRecoveryAsync",
            System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.NonPublic)
            ?? throw new InvalidOperationException(
                "Restricted recovery claim is unavailable.");

        return await (Task<AgentExecutionLease?>)method.Invoke(
            store,
            new object[] {
                executionId,
                caller,
                CancellationToken.None
            })!;
    }

    [Fact]
    public Task GrantInsertFailureRollsBackExecution() =>
        WithWorkflow(async (workflowId, caller) =>
        {
            var executionId = Guid.NewGuid();

            await using var db = Open();

            var store = new PostgresAgentExecutionStore(db);

            // The following isolated failure fixture uses generated identifiers.
            // No identifiers or SQL fragments originate from external input.
            // Force an insertion failure through a temporary test trigger.
            // The trigger is removed in the finally block.

            var suffix = executionId.ToString("N");
            var functionName = "e103_fail_" + suffix;
            var triggerName = "e103_trigger_" + suffix;

            try
            {
#pragma warning disable EF1002
                // SQL identifiers originate exclusively from Guid.ToString("N").
                await db.Database.ExecuteSqlRawAsync($"""
                    CREATE FUNCTION {functionName}()
                    RETURNS trigger LANGUAGE plpgsql AS $body$
                    BEGIN
                        IF NEW."ExecutionId" = '{executionId}'::uuid THEN
                            RAISE EXCEPTION 'E103 forced grant failure';
                        END IF;
                        RETURN NEW;
                    END;
                    $body$;

                    CREATE TRIGGER {triggerName}
                    BEFORE INSERT
                    ON agent_execution_authorization_grants
                    FOR EACH ROW
                    EXECUTE FUNCTION {functionName}();
                    """);
#pragma warning restore EF1002

                var exception = await Assert.ThrowsAsync<
                    Npgsql.PostgresException>(
                    () => store.AdmitAuthenticatedAsync(
                        executionId,
                        workflowId,
                        caller,
                        Input,
                        TimeSpan.FromMinutes(5),
                        default));

                Assert.Contains(
                    "E103 forced grant failure",
                    exception.MessageText);

                await using var verification = Open();

                Assert.False(await verification.AgentExecutions
                    .AnyAsync(x => x.Id == executionId));

                Assert.False(await verification
                    .Set<AgentExecutionAuthorizationGrant>()
                    .AnyAsync(x => x.ExecutionId == executionId));
            }
            finally
            {
#pragma warning disable EF1002
                // SQL identifiers originate exclusively from Guid.ToString("N").
                await db.Database.ExecuteSqlRawAsync($"""
                    DROP TRIGGER IF EXISTS {triggerName}
                    ON agent_execution_authorization_grants;

                    DROP FUNCTION IF EXISTS {functionName}();
                    """);
#pragma warning restore EF1002
            }
        });

    [Fact]
    public Task ValidGrantAllowsRestrictedRecoveryClaim() =>
        WithWorkflow(async (workflowId, caller) =>
        {
            var executionId = Guid.NewGuid();

            await using var db = Open();

            var store = new PostgresAgentExecutionStore(db);

            await store.AdmitAuthenticatedAsync(
                executionId, workflowId, caller, Input,
                TimeSpan.FromMinutes(5), default);

            var lease = await ClaimRecovery(
                store, executionId, caller);

            Assert.NotNull(lease);
            Assert.Equal(executionId, lease.ExecutionId);
            Assert.Equal(0, lease.Stage);
            Assert.Equal(1, lease.Attempt);
        });

    [Fact]
    public Task HistoricalExecutionCannotBeRecoveredWithoutGrant() =>
        WithWorkflow(async (workflowId, caller) =>
        {
            var executionId = Guid.NewGuid();

            await using var db = Open();

            var store = new PostgresAgentExecutionStore(db);

            await store.CreateOrGetAsync(
                executionId, workflowId, caller,
                TimeSpan.FromMinutes(5), default);

            Assert.Null(await ClaimRecovery(
                store, executionId, caller));

            var state = await store.GetAsync(
                executionId, caller, default);

            Assert.NotNull(state);
            Assert.Equal("Pending", state.Status);
            Assert.Equal(0, state.AttemptCount);
        });

    [Theory]
    [InlineData("tenant")]
    [InlineData("requester")]
    [InlineData("workflow")]
    [InlineData("digest")]
    [InlineData("deadline")]
    [InlineData("revoked")]
    public Task InvalidPersistedGrantCannotAuthorizeRecovery(
        string mismatch) =>
        WithWorkflow(async (workflowId, caller) =>
        {
            var executionId = Guid.NewGuid();

            await using var db = Open();

            var store = new PostgresAgentExecutionStore(db);

            await store.AdmitAuthenticatedAsync(
                executionId, workflowId, caller, Input,
                TimeSpan.FromMinutes(5), default);

            var grants = db.Set<AgentExecutionAuthorizationGrant>()
                .Where(x => x.ExecutionId == executionId);

            switch (mismatch)
            {
                case "tenant":
                    await grants.ExecuteUpdateAsync(s =>
                        s.SetProperty(x => x.TenantId, "foreign"));
                    break;

                case "requester":
                    await grants.ExecuteUpdateAsync(s =>
                        s.SetProperty(x => x.RequesterId, "foreign"));
                    break;

                case "workflow":
                    await grants.ExecuteUpdateAsync(s =>
                        s.SetProperty(x => x.WorkflowId, Guid.NewGuid()));
                    break;

                case "digest":
                    await grants.ExecuteUpdateAsync(s =>
                        s.SetProperty(
                            x => x.InputDigest,
                            new string('a', 64)));
                    break;

                case "deadline":
                    await grants.ExecuteUpdateAsync(s =>
                        s.SetProperty(
                            x => x.ExpiresAt,
                            x => x.ExpiresAt.AddSeconds(1)));
                    break;

                case "revoked":
                    await grants.ExecuteDeleteAsync();
                    break;

                default:
                    throw new InvalidOperationException();
            }

            Assert.Null(await ClaimRecovery(
                store, executionId, caller));

            var state = await store.GetAsync(
                executionId, caller, default);

            Assert.NotNull(state);
            Assert.Equal("Pending", state.Status);
            Assert.Equal(0, state.AttemptCount);

            Assert.Empty(await store.ReadMemoryAsync(
                executionId, caller, default));
        });

    [Fact]
    public Task RevokedGrantPreventsRecoveryCheckpointAndRetry() =>
        WithWorkflow(async (workflowId, caller) =>
        {
            var executionId = Guid.NewGuid();

            await using var db = Open();

            var store = new PostgresAgentExecutionStore(db);

            await store.AdmitAuthenticatedAsync(
                executionId, workflowId, caller, Input,
                TimeSpan.FromMinutes(5), default);

            var lease = await ClaimRecovery(
                store, executionId, caller);

            Assert.NotNull(lease);

            await db.Set<AgentExecutionAuthorizationGrant>()
                .Where(x => x.ExecutionId == executionId)
                .ExecuteDeleteAsync();

            var flags =
                System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic;

            var checkpoint = typeof(PostgresAgentExecutionStore)
                .GetMethod("CheckpointRecoveryAsync", flags)
                ?? throw new InvalidOperationException();

            var retry = typeof(PostgresAgentExecutionStore)
                .GetMethod("ReleaseRecoveryForRetryAsync", flags)
                ?? throw new InvalidOperationException();

            Assert.False(await (Task<bool>)checkpoint.Invoke(
                store,
                new object[] {
                    lease,
                    caller,
                    new AgentResult(true, "Unauthorized output"),
                    CancellationToken.None
                })!);

            Assert.False(await (Task<bool>)retry.Invoke(
                store,
                new object[] {
                    lease,
                    caller,
                    CancellationToken.None
                })!);

            Assert.Empty(await store.ReadMemoryAsync(
                executionId, caller, default));

            var state = await store.GetAsync(
                executionId, caller, default);

            Assert.NotNull(state);
            Assert.Equal(0, state.NextStage);
            Assert.Equal(1, state.AttemptCount);
        });

    [Fact]
    public Task ExpiredAuthenticatedExecutionIsFinalized() =>
        WithWorkflow(async (workflowId, caller) =>
        {
            var executionId = Guid.NewGuid();

            await using var db = Open();

            var store = new PostgresAgentExecutionStore(db);

            await store.AdmitAuthenticatedAsync(
                executionId, workflowId, caller, Input,
                TimeSpan.FromMinutes(5), default);

            var lease = await ClaimRecovery(
                store, executionId, caller);

            Assert.NotNull(lease);

            var expired = DateTimeOffset.UtcNow.AddSeconds(-1);
            var created = expired.AddMinutes(-5);

            await db.AgentExecutions
                .Where(x => x.Id == executionId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.CreatedAt, created)
                    .SetProperty(x => x.DeadlineAt, expired)
                    .SetProperty(x => x.LeaseExpiresAt, expired));

            await db.Set<AgentExecutionAuthorizationGrant>()
                .Where(x => x.ExecutionId == executionId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.AuthorizedAt, created)
                    .SetProperty(x => x.ExpiresAt, expired));

            await store.FinalizeExpiredAuthenticatedExecutionsAsync(
                default);

            var state = await db.AgentExecutions
                .AsNoTracking()
                .SingleAsync(x => x.Id == executionId);

            Assert.Equal("Failed", state.Status);
            Assert.Equal(
                "ExecutionBudgetExhausted",
                state.FailureCode);

            Assert.Null(state.LeaseToken);
            Assert.Null(state.LeaseExpiresAt);

            Assert.Null(await ClaimRecovery(
                store, executionId, caller));

            Assert.False(await store.CheckpointAsync(
                lease, caller,
                new AgentResult(true, "Late output"),
                default));

            Assert.Empty(await store.ReadMemoryAsync(
                executionId, caller, default));
        });

    [Fact]
    public Task ExpirationSweepDoesNotModifyHistoricalExecution() =>
        WithWorkflow(async (workflowId, caller) =>
        {
            var executionId = Guid.NewGuid();

            await using var db = Open();

            var store = new PostgresAgentExecutionStore(db);

            await store.CreateOrGetAsync(
                executionId, workflowId, caller,
                TimeSpan.FromMinutes(5), default);

            var expired = DateTimeOffset.UtcNow.AddSeconds(-1);

            await db.AgentExecutions
                .Where(x => x.Id == executionId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(
                        x => x.CreatedAt,
                        expired.AddMinutes(-5))
                    .SetProperty(
                        x => x.DeadlineAt,
                        expired));

            await store.FinalizeExpiredAuthenticatedExecutionsAsync(
                default);

            var state = await store.GetAsync(
                executionId, caller, default);

            Assert.NotNull(state);
            Assert.Equal("Pending", state.Status);
            Assert.Equal(0, state.AttemptCount);
        });

    [Fact]
    public Task ExpirationSweepPreservesCancelledExecution() =>
        WithWorkflow(async (workflowId, caller) =>
        {
            var executionId = Guid.NewGuid();

            await using var db = Open();

            var store = new PostgresAgentExecutionStore(db);

            await store.AdmitAuthenticatedAsync(
                executionId, workflowId, caller, Input,
                TimeSpan.FromMinutes(5), default);

            Assert.True(await store.CancelAsync(
                executionId, caller, default));

            var expired = DateTimeOffset.UtcNow.AddSeconds(-1);
            var created = expired.AddMinutes(-5);

            await db.AgentExecutions
                .Where(x => x.Id == executionId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.CreatedAt, created)
                    .SetProperty(x => x.DeadlineAt, expired));

            await db.Set<AgentExecutionAuthorizationGrant>()
                .Where(x => x.ExecutionId == executionId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.AuthorizedAt, created)
                    .SetProperty(x => x.ExpiresAt, expired));

            await store.FinalizeExpiredAuthenticatedExecutionsAsync(
                default);

            var state = await store.GetAsync(
                executionId, caller, default);

            Assert.NotNull(state);
            Assert.Equal("Cancelled", state.Status);
            Assert.Equal("Cancelled", state.FailureCode);
        });

    [Fact]
    public Task ConcurrentRecoveryClaimsHaveExactlyOneWinner() =>
        WithWorkflow(async (workflowId, caller) =>
        {
            var executionId = Guid.NewGuid();

            await using (var db = Open())
            {
                await new PostgresAgentExecutionStore(db)
                    .AdmitAuthenticatedAsync(
                        executionId, workflowId, caller, Input,
                        TimeSpan.FromMinutes(5), default);
            }

            async Task<AgentExecutionLease?> Claim()
            {
                await using var db = Open();

                return await ClaimRecovery(
                    new PostgresAgentExecutionStore(db),
                    executionId,
                    caller);
            }

            var results = await Task.WhenAll(
                Enumerable.Range(0, 8).Select(_ => Claim()));

            Assert.Single(results, x => x is not null);
        });

    [Fact]
    public Task RecoveryClaimRechecksGrantAfterConcurrentRevocation() =>
        WithWorkflow(async (workflowId, caller) =>
        {
            var executionId = Guid.NewGuid();

            await using var holder = Open();

            await new PostgresAgentExecutionStore(holder)
                .AdmitAuthenticatedAsync(
                    executionId, workflowId, caller, Input,
                    TimeSpan.FromMinutes(5), default);

            await using var transaction =
                await holder.Database.BeginTransactionAsync();

            await holder.Database.ExecuteSqlInterpolatedAsync($"""
                SELECT "Id"
                FROM agent_executions
                WHERE "Id" = {executionId}
                FOR UPDATE
                """);

            await using var contender = Open();

            var competingStore =
                new PostgresAgentExecutionStore(contender);

            var pending = ClaimRecovery(
                competingStore, executionId, caller);

            await Task.Delay(500);

            Assert.False(pending.IsCompleted);

            await holder.Set<AgentExecutionAuthorizationGrant>()
                .Where(x => x.ExecutionId == executionId)
                .ExecuteDeleteAsync();

            await transaction.CommitAsync();

            Assert.Null(await pending);

            var state = await competingStore.GetAsync(
                executionId, caller, default);

            Assert.NotNull(state);
            Assert.Equal("Pending", state.Status);
            Assert.Equal(0, state.AttemptCount);
        });

    [Fact]
    public Task RecoveryCheckpointRechecksGrantAfterConcurrentRevocation() =>
        WithWorkflow(async (workflowId, caller) =>
        {
            var executionId = Guid.NewGuid();

            await using var holder = Open();

            var initialStore =
                new PostgresAgentExecutionStore(holder);

            await initialStore.AdmitAuthenticatedAsync(
                executionId, workflowId, caller, Input,
                TimeSpan.FromMinutes(5), default);

            var lease = await ClaimRecovery(
                initialStore, executionId, caller);

            Assert.NotNull(lease);

            await using var transaction =
                await holder.Database.BeginTransactionAsync();

            await holder.Database.ExecuteSqlInterpolatedAsync($"""
                SELECT "Id"
                FROM agent_executions
                WHERE "Id" = {executionId}
                FOR UPDATE
                """);

            await using var contender = Open();

            var competingStore =
                new PostgresAgentExecutionStore(contender);

            var method = typeof(PostgresAgentExecutionStore)
                .GetMethod(
                    "CheckpointRecoveryAsync",
                    System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.NonPublic)
                ?? throw new InvalidOperationException();

            var pending = (Task<bool>)method.Invoke(
                competingStore,
                new object[] {
                    lease,
                    caller,
                    new AgentResult(true, "Revoked output"),
                    CancellationToken.None
                })!;

            await Task.Delay(500);

            Assert.False(pending.IsCompleted);

            await holder.Set<AgentExecutionAuthorizationGrant>()
                .Where(x => x.ExecutionId == executionId)
                .ExecuteDeleteAsync();

            await transaction.CommitAsync();

            Assert.False(await pending);

            Assert.Empty(await competingStore.ReadMemoryAsync(
                executionId, caller, default));

            var state = await competingStore.GetAsync(
                executionId, caller, default);

            Assert.NotNull(state);
            Assert.Equal(0, state.NextStage);
        });

    [Fact]
    public Task ActualWorkerProcessRecoversAuthenticatedExecution() =>
        WithWorkflow(async (workflowId, caller) =>
        {
            var executionId = Guid.NewGuid();
            var historicalId = Guid.NewGuid();
            var cancelledId = Guid.NewGuid();

            var storage = Path.Combine(
                Path.GetTempPath(),
                "nexus-e103-worker-" + executionId.ToString("N"));

            Directory.CreateDirectory(storage);

            await using var db = Open();

            var store = new PostgresAgentExecutionStore(db);

            await store.AdmitAuthenticatedAsync(
                executionId,
                workflowId,
                caller,
                Input,
                TimeSpan.FromMinutes(5),
                default);

            await store.CreateOrGetAsync(
                historicalId,
                workflowId,
                caller,
                TimeSpan.FromMinutes(5),
                default);

            await store.AdmitAuthenticatedAsync(
                cancelledId,
                workflowId,
                caller,
                Input,
                TimeSpan.FromMinutes(5),
                default);

            Assert.True(await store.CancelAsync(
                cancelledId, caller, default));

            var originalLease = await store.TryClaimAsync(
                executionId, caller, default);

            Assert.NotNull(originalLease);

            Assert.True(await store.CheckpointAsync(
                originalLease,
                caller,
                new AgentResult(true, "Supervisor accepted."),
                default));

            var interruptedLease = await store.TryClaimAsync(
                executionId, caller, default);

            Assert.NotNull(interruptedLease);
            Assert.Equal(1, interruptedLease.Stage);

            await db.AgentExecutions
                .Where(x => x.Id == executionId)
                .ExecuteUpdateAsync(s => s.SetProperty(
                    x => x.LeaseExpiresAt,
                    DateTimeOffset.UtcNow.AddSeconds(-1)));

            var root = Environment.GetEnvironmentVariable(
                "NEXUS_RECOVERY_ACCEPTANCE_ROOT");

            if (string.IsNullOrWhiteSpace(root))
            {
                var directory = new DirectoryInfo(
                    AppContext.BaseDirectory);

                while (directory is not null &&
                    !File.Exists(Path.Combine(
                        directory.FullName, "NexusAgent.slnx")))
                {
                    directory = directory.Parent;
                }

                root = directory?.FullName
                    ?? throw new InvalidOperationException(
                        "Repository root could not be located.");
            }

            var workerDirectory = Path.Combine(
                root, "src", "NexusAgent.Workers");

            var dll = Path.Combine(
                workerDirectory,
                "bin", "Release", "net10.0",
                "NexusAgent.Workers.dll");

            Assert.True(File.Exists(dll), dll);

            var start = new System.Diagnostics.ProcessStartInfo("dotnet")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                WorkingDirectory = workerDirectory
            };

            start.ArgumentList.Add(dll);

            start.Environment["DOTNET_ENVIRONMENT"] = "Production";
            start.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
            start.Environment["ConnectionStrings__NexusAgent"] =
                ConnectionString;

            start.Environment["DocumentStorage__RootPath"] = storage;
            start.Environment["Agents__EnableAuthenticatedRecovery"] =
                "true";

            // This acceptance proves autonomous recovery and fencing.
            // It deliberately does not invoke external inference.
            start.Environment["Embeddings__Provider"] = "Disabled";
            start.Environment["GroundedAnswers__Provider"] = "Disabled";

            var output = new System.Collections.Concurrent
                .ConcurrentQueue<string>();

            using var process =
                new System.Diagnostics.Process { StartInfo = start };

            process.OutputDataReceived += (_, args) =>
            {
                if (args.Data is not null)
                    output.Enqueue(args.Data);
            };

            process.ErrorDataReceived += (_, args) =>
            {
                if (args.Data is not null)
                    output.Enqueue(args.Data);
            };

            var started = false;

            try
            {
                started = process.Start();
                Assert.True(started);

                process.BeginOutputReadLine();
                process.BeginErrorReadLine();

                using var budget = new CancellationTokenSource(
                    TimeSpan.FromSeconds(60));

                var recovered = false;

                while (!budget.IsCancellationRequested)
                {
                    Assert.False(
                        process.HasExited,
                        string.Join(Environment.NewLine, output));

                    await using var observer = Open();

                    var state = await observer.AgentExecutions
                        .AsNoTracking()
                        .SingleAsync(
                            x => x.Id == executionId,
                            budget.Token);

                    if (state.NextStage > interruptedLease.Stage)
                    {
                        recovered = true;
                        break;
                    }

                    await Task.Delay(250, budget.Token);
                }

                Assert.True(
                    recovered,
                    string.Join(Environment.NewLine, output));

                await using var verification = Open();

                var recoveredStore =
                    new PostgresAgentExecutionStore(verification);

                var memory = await recoveredStore.ReadMemoryAsync(
                    executionId, caller, default);

                Assert.True(memory.Count >= 2);

                Assert.Equal(
                    "Supervisor accepted.",
                    memory[0].Output);

                Assert.Equal(
                    BoundedAgentPlan.GetInvocationId(executionId, 0),
                    memory[0].InvocationId);

                Assert.Equal(
                    BoundedAgentPlan.GetInvocationId(executionId, 1),
                    memory[1].InvocationId);

                Assert.False(await recoveredStore.CheckpointAsync(
                    interruptedLease,
                    caller,
                    new AgentResult(true, "Stale interrupted output"),
                    default));

                var historical = await recoveredStore.GetAsync(
                    historicalId, caller, default);

                Assert.NotNull(historical);
                Assert.Equal("Pending", historical.Status);
                Assert.Equal(0, historical.NextStage);
                Assert.Equal(0, historical.AttemptCount);

                Assert.Empty(await recoveredStore.ReadMemoryAsync(
                    historicalId, caller, default));

                var cancelled = await recoveredStore.GetAsync(
                    cancelledId, caller, default);

                Assert.NotNull(cancelled);
                Assert.Equal("Cancelled", cancelled.Status);
                Assert.Equal(0, cancelled.NextStage);
                Assert.Equal(0, cancelled.AttemptCount);

                Assert.Empty(await recoveredStore.ReadMemoryAsync(
                    cancelledId, caller, default));
            }
            catch (Exception exception)
            {
                throw new InvalidOperationException(
                    "Worker-process acceptance failed." +
                    Environment.NewLine +
                    string.Join(Environment.NewLine, output),
                    exception);
            }
            finally
            {
                if (started && !process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    await process.WaitForExitAsync();
                }

                var evidenceDirectory =
                    Environment.GetEnvironmentVariable(
                        "NEXUS_RECOVERY_ACCEPTANCE_EVIDENCE");

                if (!string.IsNullOrWhiteSpace(evidenceDirectory))
                {
                    await File.WriteAllLinesAsync(
                        Path.Combine(
                            evidenceDirectory,
                            "worker-process.txt"),
                        output);
                }

                if (Directory.Exists(storage))
                    Directory.Delete(storage, recursive: true);
            }
        });
}