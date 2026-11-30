using NexusAgent.Api.Identity;
using NexusAgent.Application.Agents;
using NexusAgent.Application.Workflows;

namespace NexusAgent.Api.Agents;

public sealed class TrustedAgentAuthorizationPolicy(
    IHttpContextAccessor accessor)
    : IAgentAuthorizationPolicy
{
    public bool IsAuthorized(
        WorkflowAccess caller,
        string agentName)
    {
        var principal = accessor.HttpContext?.User;

        if (principal is null)
            return false;

        var identity =
            TrustedRequestIdentity.FromPrincipal(principal);

        return identity is not null
            && principal.IsInRole("NexusAgent.AgentExecutor")
            && string.Equals(
                identity.TenantId,
                caller.TenantId,
                StringComparison.Ordinal)
            && string.Equals(
                identity.RequesterId,
                caller.RequesterId,
                StringComparison.Ordinal)
            && agentName is (
                AgentNames.Supervisor
                or AgentNames.Policy
                or AgentNames.Knowledge
                or AgentNames.Verifier);
    }
}