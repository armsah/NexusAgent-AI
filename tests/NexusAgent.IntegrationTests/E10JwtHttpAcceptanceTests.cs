using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using NexusAgent.Api.Identity;
using Xunit;

namespace NexusAgent.IntegrationTests;

public sealed class E10JwtHttpAcceptanceTests
{
    [Fact]
    public async Task SignedTokensEnforceIdentityAndRolePolicies()
    {
        using var signingRsa = RSA.Create(2048);
        using var foreignRsa = RSA.Create(2048);
        using var tlsRsa = RSA.Create(2048);

        var signingKey = new RsaSecurityKey(signingRsa)
        {
            KeyId = "acceptance-signing-key"
        };

        var foreignKey = new RsaSecurityKey(foreignRsa)
        {
            KeyId = signingKey.KeyId
        };

        var certificateRequest = new CertificateRequest(
            "CN=localhost",
            tlsRsa,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);

        var san = new SubjectAlternativeNameBuilder();
        san.AddDnsName("localhost");
        san.AddIpAddress(IPAddress.Loopback);
        certificateRequest.CertificateExtensions.Add(san.Build());

        certificateRequest.CertificateExtensions.Add(
            new X509BasicConstraintsExtension(
                false, false, 0, true));

        certificateRequest.CertificateExtensions.Add(
            new X509KeyUsageExtension(
                X509KeyUsageFlags.DigitalSignature |
                X509KeyUsageFlags.KeyEncipherment,
                true));

        certificateRequest.CertificateExtensions.Add(
            new X509EnhancedKeyUsageExtension(
                new OidCollection
                {
                    new Oid("1.3.6.1.5.5.7.3.1")
                },
                false));

        using var generatedCertificate =
            certificateRequest.CreateSelfSigned(
                DateTimeOffset.UtcNow.AddMinutes(-5),
                DateTimeOffset.UtcNow.AddHours(1));

        var pfxPassword = Convert.ToHexString(
            RandomNumberGenerator.GetBytes(32));

        var pfx = generatedCertificate.Export(
            X509ContentType.Pfx, pfxPassword);

        using var certificate =
            X509CertificateLoader.LoadPkcs12(
                pfx,
                pfxPassword,
                X509KeyStorageFlags.UserKeySet |
                X509KeyStorageFlags.Exportable);

        CryptographicOperations.ZeroMemory(pfx);

        Assert.True(certificate.HasPrivateKey);

        var issuerBuilder = WebApplication.CreateBuilder(
            new WebApplicationOptions
            {
                EnvironmentName = "Production"
            });

        issuerBuilder.WebHost.ConfigureKestrel(options =>
            options.Listen(IPAddress.Loopback, 0,
                listen => listen.UseHttps(certificate)));

        await using var issuerApp = issuerBuilder.Build();

        string issuer = "";

        var publicKey = signingRsa.ExportParameters(false);

        issuerApp.MapGet("/.well-known/openid-configuration",
            () => Results.Json(new
            {
                issuer,
                jwks_uri = issuer + "/jwks",
                id_token_signing_alg_values_supported =
                    new[] { "RS256" }
            }));

        issuerApp.MapGet("/jwks",
            () => Results.Json(new
            {
                keys = new[]
                {
                    new
                    {
                        kty = "RSA",
                        use = "sig",
                        kid = signingKey.KeyId,
                        alg = "RS256",
                        n = Base64UrlEncoder.Encode(
                            publicKey.Modulus!),
                        e = Base64UrlEncoder.Encode(
                            publicKey.Exponent!)
                    }
                }
            }));

        await issuerApp.StartAsync();

        issuer = issuerApp.Services
            .GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!
            .Addresses.Single();

        const string audience = "nexusagent-acceptance-api";

        var apiBuilder = WebApplication.CreateBuilder(
            new WebApplicationOptions
            {
                EnvironmentName = "Production"
            });

        apiBuilder.Configuration.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["Authentication:Authority"] = issuer,
                ["Authentication:Audience"] = audience
            });

        apiBuilder.WebHost.ConfigureKestrel(options =>
            options.Listen(IPAddress.Loopback, 0,
                listen => listen.UseHttps(certificate)));

        apiBuilder.Services.AddTrustedAuthentication(
            apiBuilder.Configuration);

        // Trust only this ephemeral test certificate.
        // No production authentication options are modified.
        apiBuilder.Services.Configure<
            Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerOptions>(
            "Bearer",
            options =>
            {
                options.BackchannelHttpHandler =
                    new HttpClientHandler
                    {
                        UseProxy = false,
                        ServerCertificateCustomValidationCallback =
                            (_, presented, _, _) =>
                                presented is not null &&
                                presented.GetCertHashString() ==
                                certificate.GetCertHashString()
                    };
            });

        await using var api = apiBuilder.Build();

        api.UseAuthentication();
        api.UseAuthorization();

        api.MapGet("/caller", (HttpContext context) =>
                Results.Ok(
                    TrustedRequestIdentity.FromPrincipal(
                        context.User)))
            .RequireAuthorization(
                TrustedAuthenticationExtensions.CallerPolicy);

        api.MapGet("/approver", () => Results.Ok())
            .RequireAuthorization(
                TrustedAuthenticationExtensions.ApproverPolicy);

        api.MapGet("/executor", () => Results.Ok())
            .RequireAuthorization(
                TrustedAuthenticationExtensions.AgentPolicy);

        await api.StartAsync();

        var address = api.Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!
            .Addresses.Single();

        using var client = new HttpClient(
            new HttpClientHandler
            {
                UseProxy = false,
                ServerCertificateCustomValidationCallback =
                    (_, presented, _, _) =>
                        presented is not null &&
                        presented.GetCertHashString() ==
                        certificate.GetCertHashString()
            })
        {
            BaseAddress = new Uri(address),
            Timeout = TimeSpan.FromSeconds(30)
        };

        string Token(
            SecurityKey? key = null,
            string? tokenIssuer = null,
            string? tokenAudience = null,
            string? role = null,
            bool expired = false,
            bool future = false,
            bool omitTenant = false,
            bool omitSubject = false,
            bool duplicateTenant = false,
            string tenant = "tenant-a",
            string requester = "requester-a")
        {
            var claims = new List<Claim>();

            if (!omitTenant)
                claims.Add(new Claim("tenant_id", tenant));

            if (!omitSubject)
                claims.Add(new Claim("sub", requester));

            if (duplicateTenant)
                claims.Add(new Claim("tenant_id", "tenant-b"));

            if (role is not null)
                claims.Add(new Claim("roles", role));

            var now = DateTime.UtcNow;

            var token = new JwtSecurityToken(
                tokenIssuer ?? issuer,
                tokenAudience ?? audience,
                claims,
                notBefore: expired
                    ? now.AddMinutes(-20)
                    : future
                        ? now.AddMinutes(10)
                        : now.AddMinutes(-1),
                expires: expired
                    ? now.AddMinutes(-10)
                    : future
                        ? now.AddMinutes(20)
                        : now.AddMinutes(5),
                signingCredentials: new SigningCredentials(
                    key ?? signingKey,
                    SecurityAlgorithms.RsaSha256));

            return new JwtSecurityTokenHandler().WriteToken(token);
        }

        async Task AssertStatus(
            string route,
            string? token,
            HttpStatusCode expected)
        {
            using var request =
                new HttpRequestMessage(HttpMethod.Get, route);

            if (token is not null)
                request.Headers.Authorization =
                    new AuthenticationHeaderValue("Bearer", token);

            using var response = await client.SendAsync(request);

            Assert.Equal(expected, response.StatusCode);
        }

        var valid = Token();

        // Exercise the real application startup and endpoint mapping.
        using var factory =
            new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program>()
                .WithWebHostBuilder(builder =>
                {
                    builder.UseEnvironment("Production");

                    builder.UseSetting(
                        "DocumentStorage:RootPath",
                        Path.Combine(
                            Path.GetTempPath(),
                            "nexusagent-e101-authentication",
                            Guid.NewGuid().ToString("N")));

                    builder.UseSetting(
                        "Embeddings:Provider", "Disabled");

                    builder.UseSetting(
                        "GroundedAnswers:Provider", "Disabled");

                    builder.UseSetting(
                        "Agents:EnableDevelopmentExecution", "false");

                    builder.UseSetting(
                        "DashboardApprovals:Enabled", "false");

                    builder.UseSetting(
                        "ConnectionStrings:NexusAgent",
                        "Host=127.0.0.1;Port=1;Database=nexusagent;Username=nexusagent;Password=test_only;Timeout=1;Command Timeout=1");

                    builder.UseSetting(
                        "Authentication:Authority", issuer);

                    builder.UseSetting(
                        "Authentication:Audience", audience);

                    builder.ConfigureAppConfiguration((_, configuration) =>
                    {
                        configuration.AddInMemoryCollection(
                            new Dictionary<string, string?>
                            {
                                ["Authentication:Authority"] = issuer,
                                ["Authentication:Audience"] = audience
                            });
                    });

                    builder.ConfigureServices(services =>
                    {
                        services.Configure<
                            Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerOptions>(
                            "Bearer",
                            options =>
                            {
                                options.BackchannelHttpHandler =
                                    new HttpClientHandler
                                    {
                                        UseProxy = false,
                                        ServerCertificateCustomValidationCallback =
                                            (_, presented, _, _) =>
                                                presented is not null &&
                                                presented.GetCertHashString() ==
                                                certificate.GetCertHashString()
                                    };
                            });
                    });
                });

        using var applicationClient = factory.CreateClient(
            new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"),
                AllowAutoRedirect = false
            });

        async Task AssertApplicationIdentity(
            string? token,
            HttpStatusCode expected)
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Get, "/api/identity/me");

            if (token is not null)
                request.Headers.Authorization =
                    new AuthenticationHeaderValue("Bearer", token);

            request.Headers.Add("X-Tenant-Id", "forged-tenant");
            request.Headers.Add("X-Requester-Id", "forged-requester");

            using var response =
                await applicationClient.SendAsync(request);

            Assert.Equal(expected, response.StatusCode);

            if (expected == HttpStatusCode.OK)
            {
                using var document =
                    System.Text.Json.JsonDocument.Parse(
                        await response.Content.ReadAsStringAsync());

                Assert.Equal("tenant-a",
                    document.RootElement
                        .GetProperty("tenantId").GetString());

                Assert.Equal("requester-a",
                    document.RootElement
                        .GetProperty("requesterId").GetString());

                Assert.True(
                    response.Headers.CacheControl?.NoStore == true);
            }
        }

        await AssertApplicationIdentity(
            valid, HttpStatusCode.OK);

        await AssertApplicationIdentity(
            null, HttpStatusCode.Unauthorized);

        await AssertApplicationIdentity(
            "malformed-token", HttpStatusCode.Unauthorized);

        await AssertApplicationIdentity(
            Token(key: foreignKey), HttpStatusCode.Unauthorized);

        await AssertApplicationIdentity(
            Token(expired: true), HttpStatusCode.Unauthorized);

        await AssertApplicationIdentity(
            Token(future: true), HttpStatusCode.Unauthorized);

        await AssertApplicationIdentity(
            Token(tokenIssuer: "https://foreign.invalid"),
            HttpStatusCode.Unauthorized);

        await AssertApplicationIdentity(
            Token(tokenAudience: "foreign-api"),
            HttpStatusCode.Unauthorized);

        await AssertApplicationIdentity(
            Token(omitTenant: true), HttpStatusCode.Unauthorized);

        await AssertApplicationIdentity(
            Token(omitSubject: true), HttpStatusCode.Unauthorized);

        await AssertApplicationIdentity(
            Token(duplicateTenant: true), HttpStatusCode.Unauthorized);

        // Every mapped production resource endpoint must authenticate
        // before executing its handler or accessing PostgreSQL.
        var resourceId = Guid.NewGuid();

        var protectedRoutes = new (HttpMethod Method, string Path)[]
        {
            (HttpMethod.Post, "/api/workflows/"),
            (HttpMethod.Get, $"/api/workflows/{resourceId}"),
            (HttpMethod.Post, "/api/documents/"),
            (HttpMethod.Get, $"/api/documents/{resourceId}"),
            (HttpMethod.Get, $"/api/documents/{resourceId}/content"),
            (HttpMethod.Put, $"/api/documents/{resourceId}"),
            (HttpMethod.Put, $"/api/documents/{resourceId}/content"),
            (HttpMethod.Delete, $"/api/documents/{resourceId}"),
            (HttpMethod.Get, "/api/search/documents?query=policy"),
            (HttpMethod.Post, "/api/questions/answer")
        };

        foreach (var route in protectedRoutes)
        {
            foreach (var token in new string?[]
            {
                null,
                "malformed-token",
                Token(key: foreignKey),
                Token(expired: true),
                Token(omitTenant: true)
            })
            {
                using var request = new HttpRequestMessage(
                    route.Method, route.Path);

                if (token is not null)
                    request.Headers.Authorization =
                        new AuthenticationHeaderValue("Bearer", token);

                request.Headers.Add("X-Tenant-Id", "forged-tenant");
                request.Headers.Add("X-Requester-Id", "forged-user");

                using var response =
                    await applicationClient.SendAsync(request);

                Assert.Equal(
                    HttpStatusCode.Unauthorized,
                    response.StatusCode);
            }
        }

        // Valid credentials reach request validation without requiring
        // the deliberately unavailable database.
        using (var request = new HttpRequestMessage(
            HttpMethod.Post, "/api/workflows/"))
        {
            request.Headers.Authorization =
                new AuthenticationHeaderValue("Bearer", valid);

            request.Content = new StringContent(
                "{\"request\":\"\"}",
                System.Text.Encoding.UTF8,
                "application/json");

            using var response =
                await applicationClient.SendAsync(request);

            Assert.Equal(
                HttpStatusCode.BadRequest,
                response.StatusCode);
        }

        foreach (var path in new[]
        {
            $"/api/workflows/{resourceId}/start",
            $"/api/workflows/{resourceId}/complete",
            $"/api/workflows/{resourceId}/agents/execute",
            $"/api/dashboard/approvals/{resourceId}/decision"
        })
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Post, path);

            request.Headers.Authorization =
                new AuthenticationHeaderValue("Bearer", valid);

            using var response =
                await applicationClient.SendAsync(request);

            Assert.Equal(
                HttpStatusCode.NotFound,
                response.StatusCode);
        }

        // A separate production application host uses PostgreSQL.
        // The original unavailable-database authentication tests remain intact.
        var fixtureTenant = "e102-" + Guid.NewGuid().ToString("N");
        const string fixtureRequester = "owner";
        var fixtureRequest = "e102-workflow-" + Guid.NewGuid().ToString("N");

        const string databaseConnection =
            "Host=127.0.0.1;Port=15432;Database=nexusagent;" +
            "Username=nexusagent;Password=nexusagent_dev_only";

        var fixtureStorage = Path.Combine(
            Path.GetTempPath(), fixtureTenant);

        using var databaseFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting(
                "ConnectionStrings:NexusAgent", databaseConnection);

            builder.UseSetting(
                "DocumentStorage:RootPath", fixtureStorage);
        });

        using var databaseClient = databaseFactory.CreateClient(
            new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"),
                AllowAutoRedirect = false
            });

        var ownerToken = Token(
            tenant: fixtureTenant,
            requester: fixtureRequester);

        var foreignTenantToken = Token(
            tenant: fixtureTenant + "-foreign",
            requester: fixtureRequester);

        var foreignRequesterToken = Token(
            tenant: fixtureTenant,
            requester: "foreign-requester");

        async Task<HttpResponseMessage> SendWorkflowRequest(
            HttpMethod method,
            string path,
            string token,
            string? body = null)
        {
            using var request = new HttpRequestMessage(method, path);

            request.Headers.Authorization =
                new AuthenticationHeaderValue("Bearer", token);

            request.Headers.Add(
                "X-Tenant-Id", fixtureTenant + "-forged");

            request.Headers.Add(
                "X-Requester-Id", "forged-requester");

            if (body is not null)
                request.Content = new StringContent(
                    body,
                    System.Text.Encoding.UTF8,
                    "application/json");

            return await databaseClient.SendAsync(request);
        }

        await using var database =
            new Npgsql.NpgsqlConnection(databaseConnection);

        await database.OpenAsync();

        try
        {
            using var created = await SendWorkflowRequest(
                HttpMethod.Post,
                "/api/workflows/",
                ownerToken,
                System.Text.Json.JsonSerializer.Serialize(
                    new { request = fixtureRequest }));

            Assert.Equal(
                HttpStatusCode.Created, created.StatusCode);

            using var createdJson =
                System.Text.Json.JsonDocument.Parse(
                    await created.Content.ReadAsStringAsync());

            var workflowId = createdJson.RootElement
                .GetProperty("id").GetGuid();

            Assert.NotEqual(Guid.Empty, workflowId);

            var workflowPath = $"/api/workflows/{workflowId}";

            using var ownerRead = await SendWorkflowRequest(
                HttpMethod.Get, workflowPath, ownerToken);

            Assert.Equal(HttpStatusCode.OK, ownerRead.StatusCode);

            using var ownerJson =
                System.Text.Json.JsonDocument.Parse(
                    await ownerRead.Content.ReadAsStringAsync());

            Assert.Equal(fixtureTenant,
                ownerJson.RootElement.GetProperty("tenantId").GetString());

            Assert.Equal(fixtureRequester,
                ownerJson.RootElement.GetProperty("requesterId").GetString());

            Assert.Equal(fixtureRequest,
                ownerJson.RootElement.GetProperty("request").GetString());

            Assert.True(ownerRead.Headers.CacheControl?.NoStore == true);

            foreach (var rejectedToken in new[]
            {
                foreignTenantToken,
                foreignRequesterToken
            })
            {
                using var denied = await SendWorkflowRequest(
                    HttpMethod.Get, workflowPath, rejectedToken);

                Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
            }

            // Inspect authoritative persistence independently of HTTP output.
            await using var persisted = database.CreateCommand();

            persisted.CommandText = """
                SELECT tenant_id, requester_id, request
                FROM workflows
                WHERE id = @id
                """;

            persisted.Parameters.AddWithValue("id", workflowId);

            await using (var reader = await persisted.ExecuteReaderAsync())
            {
                Assert.True(await reader.ReadAsync());
                Assert.Equal(fixtureTenant, reader.GetString(0));
                Assert.Equal(fixtureRequester, reader.GetString(1));
                Assert.Equal(fixtureRequest, reader.GetString(2));
                Assert.False(await reader.ReadAsync());
            }

            // Production manual state transitions must remain unavailable.
            foreach (var suffix in new[] { "/start", "/complete" })
            {
                using var denied = await SendWorkflowRequest(
                    HttpMethod.Post,
                    workflowPath + suffix,
                    ownerToken);

                Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
            }

            using var finalRead = await SendWorkflowRequest(
                HttpMethod.Get, workflowPath, ownerToken);

            Assert.Equal(HttpStatusCode.OK, finalRead.StatusCode);

            using var finalJson =
                System.Text.Json.JsonDocument.Parse(
                    await finalRead.Content.ReadAsStringAsync());

            Assert.Equal("Created",
                finalJson.RootElement.GetProperty("status").GetString());
        }
        finally
        {
            // Delete only the uniquely identified synthetic workflow.
            await using var cleanup = database.CreateCommand();

            cleanup.CommandText = """
                DELETE FROM workflows
                WHERE tenant_id = @tenant
                  AND requester_id = @requester
                  AND request = @request
                """;

            cleanup.Parameters.AddWithValue("tenant", fixtureTenant);
            cleanup.Parameters.AddWithValue("requester", fixtureRequester);
            cleanup.Parameters.AddWithValue("request", fixtureRequest);

            await cleanup.ExecuteNonQueryAsync();

            await using var remaining = database.CreateCommand();

            remaining.CommandText = """
                SELECT COUNT(*)
                FROM workflows
                WHERE tenant_id = @tenant
                  AND request = @request
                """;

            remaining.Parameters.AddWithValue("tenant", fixtureTenant);
            remaining.Parameters.AddWithValue("request", fixtureRequest);

            Assert.Equal(0L,
                Convert.ToInt64(await remaining.ExecuteScalarAsync()));

            if (Directory.Exists(fixtureStorage))
                Directory.Delete(fixtureStorage, recursive: true);
        }

        await AssertStatus("/caller", valid, HttpStatusCode.OK);

        await AssertStatus(
            "/caller", null, HttpStatusCode.Unauthorized);

        await AssertStatus(
            "/caller", "invalid-token", HttpStatusCode.Unauthorized);

        await AssertStatus(
            "/caller", Token(key: foreignKey),
            HttpStatusCode.Unauthorized);

        await AssertStatus(
            "/caller", Token(tokenIssuer: "https://foreign.invalid"),
            HttpStatusCode.Unauthorized);

        await AssertStatus(
            "/caller", Token(tokenAudience: "foreign-api"),
            HttpStatusCode.Unauthorized);

        await AssertStatus(
            "/caller", Token(expired: true),
            HttpStatusCode.Unauthorized);

        await AssertStatus(
            "/caller", Token(future: true),
            HttpStatusCode.Unauthorized);

        await AssertStatus(
            "/caller", Token(omitTenant: true),
            HttpStatusCode.Unauthorized);

        await AssertStatus(
            "/caller", Token(omitSubject: true),
            HttpStatusCode.Unauthorized);

        await AssertStatus(
            "/caller", Token(duplicateTenant: true),
            HttpStatusCode.Unauthorized);

        var unsigned = new JwtSecurityTokenHandler().WriteToken(
            new JwtSecurityToken(
                issuer,
                audience,
                new[]
                {
                    new Claim("tenant_id", "tenant-a"),
                    new Claim("sub", "requester-a")
                },
                DateTime.UtcNow.AddMinutes(-1),
                DateTime.UtcNow.AddMinutes(5)));

        await AssertStatus(
            "/caller", unsigned, HttpStatusCode.Unauthorized);

        await AssertStatus(
            "/approver", valid, HttpStatusCode.Forbidden);

        await AssertStatus(
            "/executor", valid, HttpStatusCode.Forbidden);

        var approver = Token(role: "NexusAgent.Approver");
        var executor = Token(role: "NexusAgent.AgentExecutor");

        await AssertStatus(
            "/approver", approver, HttpStatusCode.OK);

        await AssertStatus(
            "/executor", executor, HttpStatusCode.OK);

        await AssertStatus(
            "/executor", approver, HttpStatusCode.Forbidden);

        await AssertStatus(
            "/approver", executor, HttpStatusCode.Forbidden);

        using var identityRequest =
            new HttpRequestMessage(HttpMethod.Get, "/caller");

        identityRequest.Headers.Authorization =
            new AuthenticationHeaderValue("Bearer", valid);

        identityRequest.Headers.Add("X-Tenant-Id", "forged-tenant");
        identityRequest.Headers.Add("X-Requester-Id", "forged-requester");

        using var identityResponse =
            await client.SendAsync(identityRequest);

        Assert.Equal(HttpStatusCode.OK, identityResponse.StatusCode);

        using var json = System.Text.Json.JsonDocument.Parse(
            await identityResponse.Content.ReadAsStringAsync());

        Assert.Equal("tenant-a",
            json.RootElement.GetProperty("tenantId").GetString());

        Assert.Equal("requester-a",
            json.RootElement.GetProperty("requesterId").GetString());
    }
}