using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using NexusAgent.Api.Agents;
using NexusAgent.Application.Agents;
using NexusAgent.Application.Workflows;
using Xunit;

namespace NexusAgent.IntegrationTests;

public sealed class E10TrustedExecutorPolicyTests
{
    private static TrustedAgentAuthorizationPolicy Policy(
        string tenant = "tenant-a",
        string requester = "requester-a",
        string? role = "NexusAgent.AgentExecutor",
        bool authenticated = true,
        bool duplicateTenant = false)
    {
        var claims = new List<Claim>
        {
            new("tenant_id", tenant),
            new("sub", requester)
        };

        if (role is not null)
            claims.Add(new Claim("roles", role));

        if (duplicateTenant)
            claims.Add(new Claim("tenant_id", tenant));

        var principal = new ClaimsPrincipal(
            new ClaimsIdentity(
                claims,
                authenticated ? "Bearer" : null,
                "sub",
                "roles"));

        var context = new DefaultHttpContext
        {
            User = principal
        };

        return new TrustedAgentAuthorizationPolicy(
            new HttpContextAccessor
            {
                HttpContext = context
            });
    }

    [Theory]
    [InlineData(AgentNames.Supervisor)]
    [InlineData(AgentNames.Policy)]
    [InlineData(AgentNames.Knowledge)]
    [InlineData(AgentNames.Verifier)]
    public void TrustedExecutorCanInvokeAllowedAgent(
        string agentName)
    {
        Assert.True(Policy().IsAuthorized(
            new WorkflowAccess("tenant-a", "requester-a"),
            agentName));
    }

    [Theory]
    [InlineData("tenant-b", "requester-a")]
    [InlineData("tenant-a", "requester-b")]
    [InlineData("tenant-b", "requester-b")]
    public void ForeignResourceIdentityIsRejected(
        string tenant,
        string requester)
    {
        Assert.False(Policy().IsAuthorized(
            new WorkflowAccess(tenant, requester),
            AgentNames.Supervisor));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("NexusAgent.Approver")]
    [InlineData("NexusAgent.AgentExecutor.Forged")]
    public void MissingOrIncorrectRoleIsRejected(
        string? role)
    {
        Assert.False(Policy(role: role).IsAuthorized(
            new WorkflowAccess("tenant-a", "requester-a"),
            AgentNames.Supervisor));
    }

    [Fact]
    public void UnauthenticatedPrincipalIsRejected()
    {
        Assert.False(
            Policy(authenticated: false).IsAuthorized(
                new WorkflowAccess("tenant-a", "requester-a"),
                AgentNames.Supervisor));
    }

    [Fact]
    public void AmbiguousTenantClaimIsRejected()
    {
        Assert.False(
            Policy(duplicateTenant: true).IsAuthorized(
                new WorkflowAccess("tenant-a", "requester-a"),
                AgentNames.Supervisor));
    }

    [Fact]
    public void UnknownAgentIsRejected()
    {
        Assert.False(Policy().IsAuthorized(
            new WorkflowAccess("tenant-a", "requester-a"),
            "unknown-agent"));
    }

    [Fact]
    public void MissingHttpContextFailsClosed()
    {
        var accessor = new HttpContextAccessor
        {
            HttpContext = null
        };

        var policy =
            new TrustedAgentAuthorizationPolicy(accessor);

        Assert.False(policy.IsAuthorized(
            new WorkflowAccess("tenant-a", "requester-a"),
            AgentNames.Supervisor));
    }
}