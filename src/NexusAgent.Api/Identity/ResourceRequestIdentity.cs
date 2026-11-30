namespace NexusAgent.Api.Identity;

public sealed record ResourceRequestIdentity(
    string TenantId,
    string RequesterId)
{
    public static ResourceRequestIdentity Resolve(
        HttpContext context,
        bool allowLocalDevelopment)
    {
        ArgumentNullException.ThrowIfNull(context);

        var trusted = TrustedRequestIdentity.FromPrincipal(
            context.User);

        if (trusted is not null)
        {
            return new ResourceRequestIdentity(
                trusted.TenantId,
                trusted.RequesterId);
        }

        if (allowLocalDevelopment &&
            !context.User.Identities.Any(x => x.IsAuthenticated) &&
            !context.Request.Headers.ContainsKey("Authorization"))
        {
            return new ResourceRequestIdentity(
                "local-development",
                "local-developer");
        }

        throw new UnauthorizedAccessException(
            "Trusted resource identity is required.");
    }
}