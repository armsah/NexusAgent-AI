using NexusAgent.Application.Agents;
using NexusAgent.Application.Workflows;

namespace NexusAgent.Infrastructure.Authorization;

internal sealed class RecoveryAgentAuthorizationPolicy
    : IAgentAuthorizationPolicy
{
    private readonly AgentExecutionAuthorizationGrant _grant;

    internal RecoveryAgentAuthorizationPolicy(
        AgentExecutionAuthorizationGrant grant)
    {
        ArgumentNullException.ThrowIfNull(grant);

        _grant = grant;
    }

    public bool IsAuthorized(
        WorkflowAccess caller,
        string agentName)
    {
        var now = DateTimeOffset.UtcNow;

        if (_grant.AuthorizedAt > now ||
            _grant.ExpiresAt <= now)
        {
            return false;
        }

        if (!string.Equals(
                _grant.Scope,
                AgentExecutionAuthorizationGrant.RecoveryScope,
                StringComparison.Ordinal))
        {
            return false;
        }

        if (!string.Equals(
                caller.TenantId,
                _grant.TenantId,
                StringComparison.Ordinal))
        {
            return false;
        }

        if (!string.Equals(
                caller.RequesterId,
                _grant.RequesterId,
                StringComparison.Ordinal))
        {
            return false;
        }

        return agentName is
            AgentNames.Supervisor or
            AgentNames.Policy or
            AgentNames.Knowledge or
            AgentNames.Verifier;
    }
}