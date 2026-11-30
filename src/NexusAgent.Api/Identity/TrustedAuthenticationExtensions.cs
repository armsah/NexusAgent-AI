using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;

namespace NexusAgent.Api.Identity;

public static class TrustedAuthenticationExtensions
{
    public const string CallerPolicy = "TrustedCaller";
    public const string ApproverPolicy = "TrustedApprover";
    public const string AgentPolicy = "TrustedAgentExecutor";

    public static IServiceCollection AddTrustedAuthentication(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var authority = configuration["Authentication:Authority"];
        var audience = configuration["Authentication:Audience"];

        var configured =
            !string.IsNullOrWhiteSpace(authority) ||
            !string.IsNullOrWhiteSpace(audience);

        if (configured &&
            (!Uri.TryCreate(authority, UriKind.Absolute, out var uri)
             || uri.Scheme != Uri.UriSchemeHttps
             || !string.IsNullOrEmpty(uri.UserInfo)
             || !string.IsNullOrEmpty(uri.Query)
             || !string.IsNullOrEmpty(uri.Fragment)
             || string.IsNullOrWhiteSpace(audience)))
        {
            throw new InvalidOperationException(
                "Authentication requires an HTTPS authority and audience.");
        }

        services.AddAuthentication(
                JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;
                options.RequireHttpsMetadata = true;
                options.IncludeErrorDetails = false;
                options.SaveToken = false;

                if (configured)
                {
                    options.Authority = authority;
                    options.Audience = audience;
                }

                options.TokenValidationParameters =
                    new TokenValidationParameters
                    {
                        ValidateIssuer = true,
                        ValidateAudience = true,
                        ValidateLifetime = true,
                        ValidateIssuerSigningKey = true,
                        RequireSignedTokens = true,
                        RequireExpirationTime = true,
                        RequireAudience = true,
                        ClockSkew = TimeSpan.FromSeconds(30),
                        NameClaimType = "sub",
                        RoleClaimType = "roles",
                        ValidAlgorithms =
                        [
                            SecurityAlgorithms.RsaSha256,
                            SecurityAlgorithms.RsaSha384,
                            SecurityAlgorithms.RsaSha512
                        ]
                    };

                options.Events = new JwtBearerEvents
                {
                    OnMessageReceived = context =>
                    {
                        if (!configured)
                            context.NoResult();

                        return Task.CompletedTask;
                    },
                    OnTokenValidated = context =>
                    {
                        if (context.Principal is null ||
                            TrustedRequestIdentity.FromPrincipal(
                                context.Principal) is null)
                        {
                            context.Fail(
                                "Invalid trusted caller identity.");
                        }

                        return Task.CompletedTask;
                    }
                };
            });

        services.AddAuthorization(options =>
        {
            options.AddPolicy(CallerPolicy, policy =>
                ConfigureCaller(policy));

            options.AddPolicy(ApproverPolicy, policy =>
            {
                ConfigureCaller(policy);
                policy.RequireRole("NexusAgent.Approver");
            });

            options.AddPolicy(AgentPolicy, policy =>
            {
                ConfigureCaller(policy);
                policy.RequireRole("NexusAgent.AgentExecutor");
            });
        });

        return services;
    }

    private static void ConfigureCaller(
        AuthorizationPolicyBuilder policy)
    {
        policy.AddAuthenticationSchemes(
            JwtBearerDefaults.AuthenticationScheme);

        policy.RequireAuthenticatedUser();

        policy.RequireAssertion(context =>
            TrustedRequestIdentity.FromPrincipal(
                context.User) is not null);
    }
}