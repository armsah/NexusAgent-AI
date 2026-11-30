using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using NexusAgent.Api.Identity;
using Xunit;

namespace NexusAgent.IntegrationTests;

public sealed class E10ResourceIdentityTests
{
    [Fact]
    public void AuthenticatedIdentityOverridesForgedHeaders()
    {
        var context = new DefaultHttpContext();

        context.User = new ClaimsPrincipal(
            new ClaimsIdentity(
                new[]
                {
                    new Claim("tenant_id", "trusted-tenant"),
                    new Claim("sub", "trusted-requester")
                },
                "Bearer"));

        context.Request.Headers["X-Tenant-Id"] = "forged-tenant";
        context.Request.Headers["X-Requester-Id"] = "forged-user";

        var identity = ResourceRequestIdentity.Resolve(
            context, false);

        Assert.Equal("trusted-tenant", identity.TenantId);
        Assert.Equal("trusted-requester", identity.RequesterId);
    }

    [Fact]
    public void ProductionRejectsAnonymousIdentity()
    {
        var context = new DefaultHttpContext();

        Assert.Throws<UnauthorizedAccessException>(() =>
            ResourceRequestIdentity.Resolve(context, false));
    }

    [Fact]
    public void LocalDevelopmentUsesFixedIdentity()
    {
        var context = new DefaultHttpContext();

        context.Request.Headers["X-Tenant-Id"] = "forged";
        context.Request.Headers["X-Requester-Id"] = "forged";

        var identity = ResourceRequestIdentity.Resolve(
            context, true);

        Assert.Equal("local-development", identity.TenantId);
        Assert.Equal("local-developer", identity.RequesterId);
    }

    [Fact]
    public void LocalDevelopmentRejectsInvalidBearerFallback()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers["Authorization"] = "Bearer invalid";

        Assert.Throws<UnauthorizedAccessException>(() =>
            ResourceRequestIdentity.Resolve(context, true));
    }

    [Fact]
    public void MalformedAuthenticatedPrincipalCannotFallback()
    {
        var context = new DefaultHttpContext();

        context.User = new ClaimsPrincipal(
            new ClaimsIdentity(
                new[] { new Claim("sub", "requester") },
                "Bearer"));

        Assert.Throws<UnauthorizedAccessException>(() =>
            ResourceRequestIdentity.Resolve(context, true));
    }

    [Fact]
    public void DuplicateTenantCannotFallback()
    {
        var context = new DefaultHttpContext();

        context.User = new ClaimsPrincipal(
            new ClaimsIdentity(
                new[]
                {
                    new Claim("tenant_id", "tenant-a"),
                    new Claim("tenant_id", "tenant-b"),
                    new Claim("sub", "requester")
                },
                "Bearer"));

        Assert.Throws<UnauthorizedAccessException>(() =>
            ResourceRequestIdentity.Resolve(context, true));
    }
}