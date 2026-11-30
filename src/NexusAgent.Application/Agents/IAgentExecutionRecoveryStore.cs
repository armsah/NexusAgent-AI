using NexusAgent.Application.Workflows;

namespace NexusAgent.Application.Agents;

public interface IAgentExecutionRecoveryStore :
    IDurableAgentExecutionStore
{
    Task<DurableAgentExecution?> OpenRecoveryAsync(
        AgentRequest request,
        WorkflowAccess caller,
        CancellationToken cancellationToken);
}