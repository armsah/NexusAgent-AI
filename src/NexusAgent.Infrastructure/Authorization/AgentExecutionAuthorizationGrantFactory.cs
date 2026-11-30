using System;

namespace NexusAgent.Infrastructure.Authorization;

internal static class AgentExecutionAuthorizationGrantFactory
{
    public static AgentExecutionAuthorizationGrant Create(
        Guid executionId,
        Guid workflowId,
        string tenantId,
        string requesterId,
        string workflowInput,
        DateTimeOffset authorizedAt,
        DateTimeOffset executionDeadline)
    {
        if (executionId == Guid.Empty)
            throw new ArgumentException(
                "Execution ID is required.",
                nameof(executionId));

        if (workflowId == Guid.Empty)
            throw new ArgumentException(
                "Workflow ID is required.",
                nameof(workflowId));

        ValidateIdentity(tenantId, nameof(tenantId));
        ValidateIdentity(requesterId, nameof(requesterId));

        if (string.IsNullOrWhiteSpace(workflowInput) ||
            workflowInput.Length > 2000)
        {
            throw new ArgumentException(
                "Invalid workflow input.",
                nameof(workflowInput));
        }

        if (executionDeadline <= authorizedAt ||
            executionDeadline - authorizedAt >
                TimeSpan.FromMinutes(5))
        {
            throw new ArgumentException(
                "Invalid execution authorization lifetime.",
                nameof(executionDeadline));
        }

        return new AgentExecutionAuthorizationGrant
        {
            ExecutionId = executionId,
            WorkflowId = workflowId,
            TenantId = tenantId,
            RequesterId = requesterId,

            Scope =
                AgentExecutionAuthorizationGrant.RecoveryScope,

            InputDigest =
                AgentExecutionAuthorizationValidator
                    .ComputeInputDigest(workflowInput),

            AuthorizedAt = authorizedAt.ToUniversalTime(),

            ExpiresAt = executionDeadline.ToUniversalTime()
        };
    }

    private static void ValidateIdentity(
        string value,
        string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value) ||
            value.Length > 128 ||
            !string.Equals(
                value,
                value.Trim(),
                StringComparison.Ordinal))
        {
            throw new ArgumentException(
                "Invalid trusted identity.",
                parameterName);
        }

        foreach (var character in value)
        {
            if (char.IsControl(character))
            {
                throw new ArgumentException(
                    "Invalid trusted identity.",
                    parameterName);
            }
        }
    }
}