using System.Security.Claims;

namespace NexusAgent.Api.Identity;

public sealed record TrustedRequestIdentity(
    string TenantId,
    string RequesterId)
{
    public const string TenantClaim = "tenant_id";
    public const string SubjectClaim = "sub";

    public static TrustedRequestIdentity? FromPrincipal(
        ClaimsPrincipal principal)
    {
        ArgumentNullException.ThrowIfNull(principal);

        var authenticated = principal.Identities
            .Where(x => x.IsAuthenticated)
            .ToArray();

        if (authenticated.Length != 1)
            return null;

        var identity = authenticated[0];

        var tenant = ReadSingle(identity, TenantClaim);
        var subject = ReadSingle(identity, SubjectClaim);

        return tenant is null || subject is null
            ? null
            : new TrustedRequestIdentity(tenant, subject);
    }

    private static string? ReadSingle(
        ClaimsIdentity identity,
        string claimType)
    {
        var values = identity.Claims
            .Where(x => string.Equals(
                x.Type, claimType, StringComparison.Ordinal))
            .Select(x => x.Value)
            .ToArray();

        if (values.Length != 1)
            return null;

        var value = values[0];

        if (string.IsNullOrWhiteSpace(value)
            || value.Length > 128
            || value != value.Trim()
            || value.Any(char.IsControl))
            return null;

        return value;
    }
}