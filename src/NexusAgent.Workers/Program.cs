using NexusAgent.Infrastructure;
using NexusAgent.Application;
using NexusAgent.Infrastructure.Authorization;
using NexusAgent.Workers;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddInfrastructure(builder.Configuration);

if (builder.Configuration.GetValue<bool>(
        "Agents:EnableAuthenticatedRecovery"))
{
    builder.Services.AddApplication();

    builder.Services.AddScoped<AgentExecutionRecoveryService>();

    builder.Services.AddHostedService<AgentExecutionRecoveryWorker>();
}
builder.Services.AddHostedService<Worker>();
builder.Services.AddHostedService<DocumentIndexWorker>();
builder.Services.AddHostedService<WorkflowKafkaWorker>();
builder.Services.AddHostedService<ApprovalExpirationWorker>();
builder.Services.AddHostedService<WorkflowToolRecoveryWorker>();

var host = builder.Build();
await host.RunAsync();
