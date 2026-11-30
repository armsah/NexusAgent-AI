using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NexusAgent.Infrastructure.Authorization;

namespace NexusAgent.Workers;

public sealed class AgentExecutionRecoveryWorker(
    IServiceScopeFactory scopes,
    ILogger<AgentExecutionRecoveryWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(
            TimeSpan.FromSeconds(5));

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();

                var recovery = scope.ServiceProvider
                    .GetRequiredService<AgentExecutionRecoveryService>();

                var processed = await recovery.RecoverBatchAsync(
                    stoppingToken);

                if (processed > 0)
                {
                    logger.LogInformation(
                        "Processed {Count} agent recovery candidates.",
                        processed);
                }
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(
                    "Agent recovery batch failed: {ErrorType}",
                    exception.GetType().Name);
            }

            if (!await timer.WaitForNextTickAsync(stoppingToken))
                break;
        }
    }
}