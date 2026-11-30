using System;
using System.Security.Cryptography;
using System.Text;

namespace NexusAgent.Infrastructure.Authorization;

public static class AgentExecutionAuthorizationValidator
{
    public static string ComputeInputDigest(string input)
    {
        ArgumentNullException.ThrowIfNull(input);

        return Convert.ToHexString(
            SHA256.HashData(
                Encoding.UTF8.GetBytes(input)))
            .ToLowerInvariant();
    }

    public static bool IsAuthorized(
        AgentExecutionAuthorizationGrant? grant,
        Guid executionId,
        Guid workflowId,
        string tenantId,
        string requesterId,
        string workflowInput,
        DateTimeOffset executionDeadline,
        DateTimeOffset now)
    {
        if (grant is null)
            return false;

        if (executionId == Guid.Empty ||
            workflowId == Guid.Empty)
            return false;

        if (string.IsNullOrWhiteSpace(tenantId) ||
            string.IsNullOrWhiteSpace(requesterId) ||
            string.IsNullOrWhiteSpace(workflowInput))
            return false;

        if (grant.ExecutionId != executionId ||
            grant.WorkflowId != workflowId)
            return false;

        if (!string.Equals(
                grant.TenantId,
                tenantId,
                StringComparison.Ordinal))
            return false;

        if (!string.Equals(
                grant.RequesterId,
                requesterId,
                StringComparison.Ordinal))
            return false;

        if (!string.Equals(
                grant.Scope,
                AgentExecutionAuthorizationGrant.RecoveryScope,
                StringComparison.Ordinal))
            return false;

        if (grant.AuthorizedAt > now ||
            grant.ExpiresAt <= now ||
            executionDeadline <= now ||
            grant.ExpiresAt <= grant.AuthorizedAt ||
            grant.ExpiresAt != executionDeadline)
            return false;

        return string.Equals(
            grant.InputDigest,
            ComputeInputDigest(workflowInput),
            StringComparison.Ordinal);
    }
}