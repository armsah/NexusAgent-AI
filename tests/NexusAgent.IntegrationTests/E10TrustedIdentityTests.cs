using System.Security.Claims;
using NexusAgent.Api.Identity;
using Xunit;

namespace NexusAgent.IntegrationTests;

public sealed class E10TrustedIdentityTests
{
    private static ClaimsPrincipal Principal(
        string? authenticationType,
        params Claim[] claims)
        => new(new ClaimsIdentity(
            claims, authenticationType));

    [Fact]
    public void AuthenticatedIdentityIsAccepted()
    {
        var principal = Principal("Bearer",
            new Claim("tenant_id", "tenant-a"),
            new Claim("sub", "requester-a"));

        var identity =
            TrustedRequestIdentity.FromPrincipal(principal);

        Assert.NotNull(identity);
        Assert.Equal("tenant-a", identity.TenantId);
        Assert.Equal("requester-a", identity.RequesterId);
    }

    [Fact]
    public void UnauthenticatedClaimsAreRejected()
    {
        Assert.Null(TrustedRequestIdentity.FromPrincipal(
            Principal(null,
                new Claim("tenant_id", "tenant-a"),
                new Claim("sub", "requester-a"))));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(" tenant-a")]
    [InlineData("tenant-a ")]
    [InlineData("tenant\n-a")]
    public void MalformedTenantIsRejected(string tenant)
    {
        Assert.Null(TrustedRequestIdentity.FromPrincipal(
            Principal("Bearer",
                new Claim("tenant_id", tenant),
                new Claim("sub", "requester-a"))));
    }

    [Theory]
    [InlineData("tenant_id")]
    [InlineData("sub")]
    public void DuplicateClaimsAreRejected(string claim)
    {
        Assert.Null(TrustedRequestIdentity.FromPrincipal(
            Principal("Bearer",
                new Claim("tenant_id", "tenant-a"),
                new Claim("sub", "requester-a"),
                new Claim(claim, "duplicate"))));
    }

    [Theory]
    [InlineData("tenant_id")]
    [InlineData("sub")]
    public void MissingClaimsAreRejected(string claim)
    {
        Assert.Null(TrustedRequestIdentity.FromPrincipal(
            Principal("Bearer", new Claim(claim, "value"))));
    }

    [Fact]
    public void OversizedClaimsAreRejected()
    {
        Assert.Null(TrustedRequestIdentity.FromPrincipal(
            Principal("Bearer",
                new Claim("tenant_id", "tenant-a"),
                new Claim("sub", new string('x', 129)))));
    }

    [Fact]
    public void MultipleAuthenticatedIdentitiesAreRejected()
    {
        var principal = new ClaimsPrincipal(
            new[]
            {
                new ClaimsIdentity(
                    new[]
                    {
                        new Claim("tenant_id", "tenant-a"),
                        new Claim("sub", "requester-a")
                    }, "Bearer"),
                new ClaimsIdentity(
                    new[] { new Claim("sub", "foreign") },
                    "Other")
            });

        Assert.Null(
            TrustedRequestIdentity.FromPrincipal(principal));
    }

    [Fact]
    public void UnauthenticatedSecondaryClaimsCannotSupplyTenant()
    {
        var principal = new ClaimsPrincipal(
            new[]
            {
                new ClaimsIdentity(
                    new[] { new Claim("sub", "requester-a") },
                    "Bearer"),
                new ClaimsIdentity(
                    new[] { new Claim("tenant_id", "foreign") })
            });

        Assert.Null(
            TrustedRequestIdentity.FromPrincipal(principal));
    }

    [Fact]
    public void ClaimNamesAreCaseSensitive()
    {
        Assert.Null(TrustedRequestIdentity.FromPrincipal(
            Principal("Bearer",
                new Claim("TENANT_ID", "tenant-a"),
                new Claim("sub", "requester-a"))));
    }
}