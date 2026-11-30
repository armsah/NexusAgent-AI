using NexusAgent.Application.Workflows;

namespace NexusAgent.Application.Agents;

public interface IAuthenticatedAgentExecutionAdmission
{
    Task<DurableAgentExecution> AdmitAuthenticatedAsync(
        Guid executionId,
        Guid workflowId,
        WorkflowAccess caller,
        string authorizedInput,
        TimeSpan timeout,
        CancellationToken cancellationToken);
}