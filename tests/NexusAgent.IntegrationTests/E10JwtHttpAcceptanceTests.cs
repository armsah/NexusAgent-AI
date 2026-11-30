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

        // Production execution requires the trusted executor role.
        // An authenticated caller without that role receives 403,
        // rather than the historical development-only 404.
        foreach (var endpoint in new[]
        {
            (HttpMethod.Post,
                $"/api/workflows/{resourceId}/agents/execute"),
            (HttpMethod.Get,
                $"/api/workflows/{resourceId}/agents/executions/{resourceId}"),
            (HttpMethod.Post,
                $"/api/workflows/{resourceId}/agents/executions/{resourceId}/cancel"),
            (HttpMethod.Get,
                $"/api/approvals/{resourceId}"),
            (HttpMethod.Post,
                $"/api/approvals/{resourceId}/decision")
        })
        {
            using var anonymousRequest =
                new HttpRequestMessage(
                    endpoint.Item1,
                    endpoint.Item2);

            using var anonymousResponse =
                await applicationClient.SendAsync(
                    anonymousRequest);

            Assert.Equal(
                HttpStatusCode.Unauthorized,
                anonymousResponse.StatusCode);

            using var unprivilegedRequest =
                new HttpRequestMessage(
                    endpoint.Item1,
                    endpoint.Item2);

            unprivilegedRequest.Headers.Authorization =
                new AuthenticationHeaderValue(
                    "Bearer", valid);

            using var unprivilegedResponse =
                await applicationClient.SendAsync(
                    unprivilegedRequest);

            Assert.Equal(
                HttpStatusCode.Forbidden,
                unprivilegedResponse.StatusCode);
        }

        foreach (var path in new[]
        {
            $"/api/workflows/{resourceId}/start",
            $"/api/workflows/{resourceId}/complete",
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

        databaseFactory.UseKestrel(0);

        using var databaseClient = databaseFactory.CreateClient();

        Assert.NotNull(databaseClient.BaseAddress);
        Assert.True(databaseClient.BaseAddress!.IsLoopback);
        Assert.NotEqual(80, databaseClient.BaseAddress.Port);
        Assert.NotEqual(443, databaseClient.BaseAddress.Port);

        Console.WriteLine(
            $"Production Kestrel address: {databaseClient.BaseAddress}");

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

            // The database acceptance host now uses a real Kestrel
            // listener, rather than the in-memory TestServer.
            Assert.True(databaseClient.BaseAddress!.IsLoopback);
            Assert.True(databaseClient.BaseAddress.Port > 0);

            var oversizedWorkflowBody =
                System.Text.Json.JsonSerializer.Serialize(
                    new { request = new string('x', 65537) });

            using (var oversizedWorkflow =
                await SendWorkflowRequest(
                    HttpMethod.Post,
                    "/api/workflows/",
                    ownerToken,
                    oversizedWorkflowBody))
            {
                Assert.Equal(
                    HttpStatusCode.RequestEntityTooLarge,
                    oversizedWorkflow.StatusCode);
            }

            // Reject excessive headers at the actual transport layer.
            using (var excessiveHeaderRequest =
                new HttpRequestMessage(HttpMethod.Get, workflowPath))
            {
                excessiveHeaderRequest.Headers.Authorization =
                    new AuthenticationHeaderValue(
                        "Bearer", ownerToken);

                excessiveHeaderRequest.Headers.TryAddWithoutValidation(
                    "X-Acceptance-Oversized",
                    new string('a', 40000));

                using var excessiveHeaderResponse =
                    await databaseClient.SendAsync(
                        excessiveHeaderRequest);

                Assert.Equal(
                    431, (int)excessiveHeaderResponse.StatusCode);
            }

            using (var excessiveHeaderCount =
                new HttpRequestMessage(HttpMethod.Get, workflowPath))
            {
                excessiveHeaderCount.Headers.Authorization =
                    new AuthenticationHeaderValue(
                        "Bearer", ownerToken);

                for (var index = 0; index < 110; index++)
                {
                    excessiveHeaderCount.Headers.TryAddWithoutValidation(
                        $"X-Acceptance-{index}", "1");
                }

                using var response =
                    await databaseClient.SendAsync(
                        excessiveHeaderCount);

                Assert.Equal(431, (int)response.StatusCode);
            }

            // Confirm the server remains healthy after rejection.
            using (var healthyOwnerRead =
                await SendWorkflowRequest(
                    HttpMethod.Get, workflowPath, ownerToken))
            {
                Assert.Equal(
                    HttpStatusCode.OK, healthyOwnerRead.StatusCode);
            }

            // Exercise unknown-length JSON over actual HTTP/1.1.
            // Use an invalid empty workflow as the positive transport
            // control: HTTP 400 demonstrates business validation was
            // reached without creating an additional fixture.
            async Task<HttpStatusCode> SendChunkedWorkflow(
                string token,
                string json)
            {
                using var request = new HttpRequestMessage(
                    HttpMethod.Post,
                    "/api/workflows/");

                request.Version = HttpVersion.Version11;

                request.VersionPolicy =
                    HttpVersionPolicy.RequestVersionExact;

                request.Headers.Authorization =
                    new AuthenticationHeaderValue(
                        "Bearer", token);

                request.Headers.TransferEncodingChunked = true;

                request.Content =
                    new E10ChunkedJsonContent(json);

                Assert.Null(request.Content.Headers.ContentLength);

                using var response =
                    await databaseClient.SendAsync(request);

                return response.StatusCode;
            }

            // Authenticated, syntactically valid JSON reaches normal
            // workflow validation and is rejected as an empty request.
            Assert.Equal(
                HttpStatusCode.BadRequest,
                await SendChunkedWorkflow(
                    ownerToken,
                    "{\"request\":\"\"}"));

            // Padding preserves valid JSON while testing transport
            // independently of the workflow request length.
            const string emptyWorkflowJson =
                "{\"request\":\"\"}";

            string PaddedWorkflowJson(int size) =>
                emptyWorkflowJson +
                new string(
                    ' ',
                    size - emptyWorkflowJson.Length);

            Assert.Equal(
                HttpStatusCode.BadRequest,
                await SendChunkedWorkflow(
                    ownerToken,
                    PaddedWorkflowJson(32768)));

            Assert.Equal(
                HttpStatusCode.BadRequest,
                await SendChunkedWorkflow(
                    ownerToken,
                    PaddedWorkflowJson(64512)));

            Assert.Equal(
                HttpStatusCode.RequestEntityTooLarge,
                await SendChunkedWorkflow(
                    ownerToken,
                    PaddedWorkflowJson(65537)));

            Assert.Equal(
                HttpStatusCode.RequestEntityTooLarge,
                await SendChunkedWorkflow(
                    ownerToken,
                    PaddedWorkflowJson(131072)));

            // Chunked transport must not bypass authentication.
            Assert.Equal(
                HttpStatusCode.Unauthorized,
                await SendChunkedWorkflow(
                    "invalid-acceptance-token",
                    emptyWorkflowJson));

            // Confirm continued authenticated operation after
            // oversized chunked request rejection.
            using (var afterChunkedRejection =
                await SendWorkflowRequest(
                    HttpMethod.Get,
                    workflowPath,
                    ownerToken))
            {
                Assert.Equal(
                    HttpStatusCode.OK,
                    afterChunkedRejection.StatusCode);
            }

            // Oversized workflow requests must not create records.
            await using (var count = database.CreateCommand())
            {
                count.CommandText = """
                    SELECT COUNT(*)
                    FROM workflows
                    WHERE tenant_id = @tenant
                    """;

                count.Parameters.AddWithValue(
                    "tenant", fixtureTenant);

                Assert.Equal(
                    1L,
                    Convert.ToInt64(
                        await count.ExecuteScalarAsync()));
            }

            await E10DurableAuthorizationAcceptance.RunAsync(
                databaseClient,
                databaseConnection,
                fixtureTenant,
                fixtureRequester,
                Token(
                    tenant: fixtureTenant,
                    requester: fixtureRequester,
                    role: "NexusAgent.AgentExecutor"),
                Token(
                    tenant: fixtureTenant + "-foreign",
                    requester: fixtureRequester,
                    role: "NexusAgent.AgentExecutor"),
                Token(
                    tenant: fixtureTenant,
                    requester: "foreign-requester",
                    role: "NexusAgent.AgentExecutor"),
                Token(
                    tenant: fixtureTenant,
                    requester: "e103-trusted-approver",
                    role: "NexusAgent.Approver"),
                Token(
                    tenant: fixtureTenant + "-foreign",
                    requester: "e103-trusted-approver",
                    role: "NexusAgent.Approver"),
                Token(
                    tenant: fixtureTenant,
                    requester: fixtureRequester,
                    role: "NexusAgent.Approver"),
                ownerToken);

            // Exercise authenticated document ownership and retrieval.
            var searchTerm = "nexusacceptance" +
                Guid.NewGuid().ToString("N");

            var documentTitle = searchTerm + " policy";
            var documentText =
                searchTerm + " requires documented authorization.";

            async Task<HttpResponseMessage> SendDocumentRequest(
                HttpMethod method,
                string path,
                string token,
                HttpContent? content = null)
            {
                using var request = new HttpRequestMessage(method, path);

                request.Headers.Authorization =
                    new AuthenticationHeaderValue("Bearer", token);

                request.Headers.Add(
                    "X-Tenant-Id", fixtureTenant + "-forged");

                request.Headers.Add(
                    "X-Requester-Id", "forged-requester");

                request.Content = content;

                return await databaseClient.SendAsync(request);
            }

            HttpContent JsonBody(object value) =>
                new StringContent(
                    System.Text.Json.JsonSerializer.Serialize(value),
                    System.Text.Encoding.UTF8,
                    "application/json");

            MultipartFormDataContent DocumentForm(bool create)
            {
                var form = new MultipartFormDataContent();

                var file = new ByteArrayContent(
                    System.Text.Encoding.UTF8.GetBytes(documentText));

                file.Headers.ContentType =
                    new MediaTypeHeaderValue("text/plain");

                form.Add(file, "file", "acceptance.txt");

                if (create)
                {
                    form.Add(
                        new StringContent(documentTitle), "title");

                    form.Add(
                        new StringContent("Internal"), "classification");
                }
                else
                {
                    form.Add(
                        new StringContent("1"), "expectedVersion");
                }

                return form;
            }

            try
            {
                using var upload = await SendDocumentRequest(
                    HttpMethod.Post,
                    "/api/documents/",
                    ownerToken,
                    DocumentForm(true));

                Assert.Equal(HttpStatusCode.Created, upload.StatusCode);

                using var uploadedJson =
                    System.Text.Json.JsonDocument.Parse(
                        await upload.Content.ReadAsStringAsync());

                var documentId = uploadedJson.RootElement
                    .GetProperty("documentId").GetGuid();

                Assert.NotEqual(Guid.Empty, documentId);

                var documentPath = $"/api/documents/{documentId}";

                using var metadata = await SendDocumentRequest(
                    HttpMethod.Get, documentPath, ownerToken);

                Assert.Equal(HttpStatusCode.OK, metadata.StatusCode);

                using var content = await SendDocumentRequest(
                    HttpMethod.Get,
                    documentPath + "/content",
                    ownerToken);

                Assert.Equal(HttpStatusCode.OK, content.StatusCode);

                Assert.Equal(documentText,
                    await content.Content.ReadAsStringAsync());

                // Verify ownership and ACL directly in PostgreSQL.
                await using (var ownership = database.CreateCommand())
                {
                    ownership.CommandText = """
                        SELECT tenant_id, owner_id, version,
                               content_version, title,
                               allowed_principal_ids
                        FROM knowledge_documents
                        WHERE id = @id
                        """;

                    ownership.Parameters.AddWithValue("id", documentId);

                    await using var reader =
                        await ownership.ExecuteReaderAsync();

                    Assert.True(await reader.ReadAsync());
                    Assert.Equal(fixtureTenant, reader.GetString(0));
                    Assert.Equal(fixtureRequester, reader.GetString(1));
                    Assert.Equal(1, reader.GetInt32(2));
                    Assert.Equal(1, reader.GetInt32(3));
                    Assert.Equal(documentTitle, reader.GetString(4));

                    Assert.Equal(
                        new[] { fixtureRequester },
                        reader.GetFieldValue<string[]>(5));

                    Assert.False(await reader.ReadAsync());
                }

                foreach (var rejectedToken in new[]
                {
                    foreignTenantToken,
                    foreignRequesterToken
                })
                {
                    foreach (var suffix in new[] { "", "/content" })
                    {
                        using var denied = await SendDocumentRequest(
                            HttpMethod.Get,
                            documentPath + suffix,
                            rejectedToken);

                        Assert.Equal(
                            HttpStatusCode.NotFound, denied.StatusCode);
                    }

                    using var update = await SendDocumentRequest(
                        HttpMethod.Put,
                        documentPath,
                        rejectedToken,
                        JsonBody(new
                        {
                            expectedVersion = 1,
                            title = "Unauthorized mutation",
                            classification = "Internal"
                        }));

                    Assert.Equal(
                        HttpStatusCode.NotFound, update.StatusCode);

                    using var contentUpdate = await SendDocumentRequest(
                        HttpMethod.Put,
                        documentPath + "/content",
                        rejectedToken,
                        DocumentForm(false));

                    Assert.Equal(
                        HttpStatusCode.NotFound, contentUpdate.StatusCode);

                    using var deletion = await SendDocumentRequest(
                        HttpMethod.Delete,
                        documentPath,
                        rejectedToken,
                        JsonBody(new { expectedVersion = 1 }));

                    Assert.Equal(
                        HttpStatusCode.NotFound, deletion.StatusCode);
                }

                // Deterministically seed the current lexical index.
                // This tests the real retrieval SQL without waiting for
                // asynchronous indexing or invoking external inference.
                await using (var index = database.CreateCommand())
                {
                    index.CommandText = """
                        INSERT INTO document_search_indexes
                            (document_id, tenant_id, content_version,
                             content, indexed_at)
                        VALUES (@id, @tenant, 1, @content, CURRENT_TIMESTAMP)
                        ON CONFLICT (document_id)
                        DO UPDATE SET
                            tenant_id = EXCLUDED.tenant_id,
                            content_version = EXCLUDED.content_version,
                            content = EXCLUDED.content,
                            indexed_at = EXCLUDED.indexed_at
                        """;

                    index.Parameters.AddWithValue("id", documentId);
                    index.Parameters.AddWithValue("tenant", fixtureTenant);
                    index.Parameters.AddWithValue("content", documentText);

                    await index.ExecuteNonQueryAsync();
                }

                async Task<Guid[]> Search(string token)
                {
                    using var response = await SendDocumentRequest(
                        HttpMethod.Get,
                        "/api/search/documents?query=" +
                            Uri.EscapeDataString(searchTerm),
                        token);

                    Assert.Equal(HttpStatusCode.OK, response.StatusCode);

                    using var json =
                        System.Text.Json.JsonDocument.Parse(
                            await response.Content.ReadAsStringAsync());

                    Assert.Equal("lexical",
                        json.RootElement.GetProperty("mode").GetString());

                    return json.RootElement
                        .GetProperty("results")
                        .EnumerateArray()
                        .Select(item => item.GetProperty("id").GetGuid())
                        .ToArray();
                }

                async Task<Guid[]> GroundedSources(
                    string token,
                    bool expectAbstention)
                {
                    using var response = await SendDocumentRequest(
                        HttpMethod.Post,
                        "/api/questions/answer",
                        token,
                        JsonBody(new { question = searchTerm }));

                    Assert.Equal(HttpStatusCode.OK, response.StatusCode);

                    using var json =
                        System.Text.Json.JsonDocument.Parse(
                            await response.Content.ReadAsStringAsync());

                    Assert.Equal(expectAbstention,
                        json.RootElement.GetProperty("abstained")
                            .GetBoolean());

                    if (expectAbstention)
                    {
                        Assert.DoesNotContain(documentText,
                            json.RootElement.GetProperty("answer")
                                .GetString() ?? "");
                    }

                    return json.RootElement
                        .GetProperty("citations")
                        .EnumerateArray()
                        .Select(item =>
                            item.GetProperty("documentId").GetGuid())
                        .ToArray();
                }

                Assert.Equal(
                    new[] { documentId },
                    await Search(ownerToken));

                Assert.Contains(
                    documentId,
                    await GroundedSources(ownerToken, false));

                foreach (var rejectedToken in new[]
                {
                    foreignTenantToken,
                    foreignRequesterToken
                })
                {
                    Assert.Empty(await Search(rejectedToken));

                    Assert.Empty(
                        await GroundedSources(rejectedToken, true));
                }

                // Confirm rejected mutations did not alter persisted state.
                await using (var unchanged = database.CreateCommand())
                {
                    unchanged.CommandText = """
                        SELECT version, content_version, title
                        FROM knowledge_documents
                        WHERE id = @id
                        """;

                    unchanged.Parameters.AddWithValue("id", documentId);

                    await using var reader =
                        await unchanged.ExecuteReaderAsync();

                    Assert.True(await reader.ReadAsync());
                    Assert.Equal(1, reader.GetInt32(0));
                    Assert.Equal(1, reader.GetInt32(1));
                    Assert.Equal(documentTitle, reader.GetString(2));
                }

                using var unchangedContent = await SendDocumentRequest(
                    HttpMethod.Get,
                    documentPath + "/content",
                    ownerToken);

                Assert.Equal(
                    HttpStatusCode.OK, unchangedContent.StatusCode);

                Assert.Equal(documentText,
                    await unchangedContent.Content.ReadAsStringAsync());

                // Keep the original lexical acceptance host unchanged.
                // Only the embedding provider is substituted in this
                // additional Production application host.
                using var hybridFactory =
                    databaseFactory.WithWebHostBuilder(builder =>
                    {
                        builder.ConfigureServices(services =>
                        {
                            services.AddSingleton<
                                NexusAgent.Application.Search.ITextEmbeddingProvider>(
                                    new E10AcceptanceEmbeddingProvider());
                        });
                    });

                using var hybridClient = hybridFactory.CreateClient(
                    new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
                    {
                        BaseAddress = new Uri("https://localhost"),
                        AllowAutoRedirect = false
                    });

                var embeddingProvider =
                    new E10AcceptanceEmbeddingProvider();

                var embedding = await embeddingProvider.EmbedAsync(
                    searchTerm);

                var vectorLiteral = "[" +
                    string.Join(",", embedding.Select(
                        value => value.ToString(
                            System.Globalization.CultureInfo.InvariantCulture))) +
                    "]";

                await using (var vector = database.CreateCommand())
                {
                    vector.CommandText = """
                        INSERT INTO document_vector_indexes
                            (document_id, tenant_id, content_version,
                             embedding_model, embedding, indexed_at)
                        VALUES
                            (@id, @tenant, 1, @model,
                             CAST(@embedding AS vector), CURRENT_TIMESTAMP)
                        ON CONFLICT (document_id)
                        DO UPDATE SET
                            tenant_id = EXCLUDED.tenant_id,
                            content_version = EXCLUDED.content_version,
                            embedding_model = EXCLUDED.embedding_model,
                            embedding = EXCLUDED.embedding,
                            indexed_at = EXCLUDED.indexed_at
                        """;

                    vector.Parameters.AddWithValue("id", documentId);
                    vector.Parameters.AddWithValue("tenant", fixtureTenant);
                    vector.Parameters.AddWithValue(
                        "model", embeddingProvider.ModelId);
                    vector.Parameters.AddWithValue(
                        "embedding", vectorLiteral);

                    await vector.ExecuteNonQueryAsync();
                }

                async Task<Guid[]> HybridSearch(
                    string token,
                    string query)
                {
                    using var request = new HttpRequestMessage(
                        HttpMethod.Get,
                        "/api/search/documents?query=" +
                        Uri.EscapeDataString(query));

                    request.Headers.Authorization =
                        new AuthenticationHeaderValue("Bearer", token);

                    request.Headers.Add(
                        "X-Tenant-Id", fixtureTenant);

                    request.Headers.Add(
                        "X-Requester-Id", fixtureRequester);

                    using var response =
                        await hybridClient.SendAsync(request);

                    Assert.Equal(
                        HttpStatusCode.OK, response.StatusCode);

                    using var json =
                        System.Text.Json.JsonDocument.Parse(
                            await response.Content.ReadAsStringAsync());

                    Assert.Equal(
                        "hybrid",
                        json.RootElement.GetProperty("mode").GetString());

                    return json.RootElement
                        .GetProperty("results")
                        .EnumerateArray()
                        .Select(item =>
                            item.GetProperty("id").GetGuid())
                        .ToArray();
                }

                // This query has no lexical match in the fixture.
                // Its positive result must come from the vector branch.
                var semanticOnlyQuery =
                    "semantic" + Guid.NewGuid().ToString("N");


                using (var lexicalOnlyRequest =
                    await SendDocumentRequest(
                        HttpMethod.Get,
                        "/api/search/documents?query=" +
                            Uri.EscapeDataString(semanticOnlyQuery),
                        ownerToken))
                {
                    Assert.Equal(
                        HttpStatusCode.OK,
                        lexicalOnlyRequest.StatusCode);

                    using var lexicalOnlyJson =
                        System.Text.Json.JsonDocument.Parse(
                            await lexicalOnlyRequest.Content
                                .ReadAsStringAsync());

                    Assert.Empty(
                        lexicalOnlyJson.RootElement
                            .GetProperty("results")
                            .EnumerateArray());
                }

                Assert.Equal(
                    new[] { documentId },
                    await HybridSearch(
                        ownerToken, semanticOnlyQuery));

                Assert.Equal(
                    new[] { documentId },
                    await HybridSearch(ownerToken, searchTerm));

                Assert.Empty(await HybridSearch(
                    foreignTenantToken, semanticOnlyQuery));

                Assert.Empty(await HybridSearch(
                    foreignRequesterToken, semanticOnlyQuery));

                Assert.Empty(await HybridSearch(
                    foreignTenantToken, searchTerm));

                Assert.Empty(await HybridSearch(
                    foreignRequesterToken, searchTerm));

                // Explicitly share the fixture with a distinct principal.
                // Direct SQL is used only to establish deterministic ACL
                // state, not to simulate a public ACL management endpoint.
                const string sharedPrincipal = "shared-reader";

                var sharedToken = Token(
                    tenant: fixtureTenant,
                    requester: sharedPrincipal);

                var foreignSharedToken = Token(
                    tenant: fixtureTenant + "-foreign",
                    requester: sharedPrincipal);

                async Task SetFixtureAcl(string[] principals)
                {
                    await using var acl = database.CreateCommand();

                    acl.CommandText = """
                        UPDATE knowledge_documents
                        SET allowed_principal_ids = @principals
                        WHERE id = @id
                          AND tenant_id = @tenant
                          AND owner_id = @owner
                        """;

                    acl.Parameters.AddWithValue(
                        "principals", principals);

                    acl.Parameters.AddWithValue(
                        "id", documentId);

                    acl.Parameters.AddWithValue(
                        "tenant", fixtureTenant);

                    acl.Parameters.AddWithValue(
                        "owner", fixtureRequester);

                    Assert.Equal(
                        1, await acl.ExecuteNonQueryAsync());
                }

                // Verify absence of implicit same-tenant access.
                Assert.Empty(await HybridSearch(
                    sharedToken, semanticOnlyQuery));

                await SetFixtureAcl(
                    new[] { fixtureRequester, sharedPrincipal });

                try
                {
                    using var sharedMetadata =
                        await SendDocumentRequest(
                            HttpMethod.Get,
                            documentPath,
                            sharedToken);

                    Assert.Equal(
                        HttpStatusCode.OK,
                        sharedMetadata.StatusCode);

                    using var sharedContent =
                        await SendDocumentRequest(
                            HttpMethod.Get,
                            documentPath + "/content",
                            sharedToken);

                    Assert.Equal(
                        HttpStatusCode.OK,
                        sharedContent.StatusCode);

                    Assert.Equal(
                        documentText,
                        await sharedContent.Content.ReadAsStringAsync());

                    Assert.Equal(
                        new[] { documentId },
                        await Search(sharedToken));

                    Assert.Equal(
                        new[] { documentId },
                        await HybridSearch(
                            sharedToken, semanticOnlyQuery));

                    Assert.Contains(
                        documentId,
                        await GroundedSources(sharedToken, false));

                    // Read sharing must not implicitly grant ownership
                    // or permission to mutate the document.
                    using var sharedMetadataMutation =
                        await SendDocumentRequest(
                            HttpMethod.Put,
                            documentPath,
                            sharedToken,
                            JsonBody(new
                            {
                                expectedVersion = 1,
                                title = "Unauthorized shared mutation",
                                classification = "Internal"
                            }));

                    Assert.Equal(
                        HttpStatusCode.NotFound,
                        sharedMetadataMutation.StatusCode);

                    using var sharedContentMutation =
                        await SendDocumentRequest(
                            HttpMethod.Put,
                            documentPath + "/content",
                            sharedToken,
                            DocumentForm(false));

                    Assert.Equal(
                        HttpStatusCode.NotFound,
                        sharedContentMutation.StatusCode);

                    using var sharedDeletion =
                        await SendDocumentRequest(
                            HttpMethod.Delete,
                            documentPath,
                            sharedToken,
                            JsonBody(new { expectedVersion = 1 }));

                    Assert.Equal(
                        HttpStatusCode.NotFound,
                        sharedDeletion.StatusCode);

                    await using (var preserved = database.CreateCommand())
                    {
                        preserved.CommandText = """
                            SELECT owner_id, title, version, content_version
                            FROM knowledge_documents
                            WHERE id = @id AND tenant_id = @tenant
                            """;

                        preserved.Parameters.AddWithValue(
                            "id", documentId);

                        preserved.Parameters.AddWithValue(
                            "tenant", fixtureTenant);

                        await using var reader =
                            await preserved.ExecuteReaderAsync();

                        Assert.True(await reader.ReadAsync());
                        Assert.Equal(fixtureRequester, reader.GetString(0));
                        Assert.Equal(documentTitle, reader.GetString(1));
                        Assert.Equal(1, reader.GetInt32(2));
                        Assert.Equal(1, reader.GetInt32(3));
                    }

                    using var preservedSharedContent =
                        await SendDocumentRequest(
                            HttpMethod.Get,
                            documentPath + "/content",
                            sharedToken);

                    Assert.Equal(
                        HttpStatusCode.OK,
                        preservedSharedContent.StatusCode);

                    Assert.Equal(
                        documentText,
                        await preservedSharedContent.Content
                            .ReadAsStringAsync());

                    // Sharing does not cross tenant boundaries.
                    Assert.Empty(await HybridSearch(
                        foreignSharedToken, semanticOnlyQuery));

                    Assert.Empty(await Search(foreignSharedToken));

                    Assert.Empty(await GroundedSources(
                        foreignSharedToken, true));

                    using var foreignSharedRead =
                        await SendDocumentRequest(
                            HttpMethod.Get,
                            documentPath,
                            foreignSharedToken);

                    Assert.Equal(
                        HttpStatusCode.NotFound,
                        foreignSharedRead.StatusCode);

                    // Other principals remain unauthorized.
                    Assert.Empty(await HybridSearch(
                        foreignRequesterToken, semanticOnlyQuery));
                }
                finally
                {
                    await SetFixtureAcl(
                        new[] { fixtureRequester });
                }

                // Revocation must apply immediately to subsequent
                // metadata, content and retrieval requests.
                foreach (var suffix in new[] { "", "/content" })
                {
                    using var revoked =
                        await SendDocumentRequest(
                            HttpMethod.Get,
                            documentPath + suffix,
                            sharedToken);

                    Assert.Equal(
                        HttpStatusCode.NotFound,
                        revoked.StatusCode);
                }

                Assert.Empty(await Search(sharedToken));

                Assert.Empty(await HybridSearch(
                    sharedToken, semanticOnlyQuery));

                Assert.Empty(await GroundedSources(
                    sharedToken, true));

                Assert.Equal(
                    new[] { documentId },
                    await HybridSearch(
                        ownerToken, semanticOnlyQuery));

                // Stale vectors must not participate in retrieval.
                async Task SetVectorVersion(int version)
                {
                    await using var command = database.CreateCommand();

                    command.CommandText = """
                        UPDATE document_vector_indexes
                        SET content_version = @version
                        WHERE document_id = @id
                          AND tenant_id = @tenant
                        """;

                    command.Parameters.AddWithValue(
                        "version", version);

                    command.Parameters.AddWithValue(
                        "id", documentId);

                    command.Parameters.AddWithValue(
                        "tenant", fixtureTenant);

                    Assert.Equal(
                        1, await command.ExecuteNonQueryAsync());
                }

                await SetVectorVersion(2);

                Assert.Empty(await HybridSearch(
                    ownerToken, semanticOnlyQuery));

                await SetVectorVersion(1);

                Assert.Equal(
                    new[] { documentId },
                    await HybridSearch(
                        ownerToken, semanticOnlyQuery));

                // Explicit owner deletion must succeed.
                using var ownerDelete = await SendDocumentRequest(
                    HttpMethod.Delete,
                    documentPath,
                    ownerToken,
                    JsonBody(new { expectedVersion = 1 }));

                Assert.Equal(HttpStatusCode.OK, ownerDelete.StatusCode);

                Assert.Empty(await HybridSearch(
                    ownerToken, semanticOnlyQuery));

                Assert.Empty(await Search(ownerToken));

                Assert.Empty(
                    await GroundedSources(ownerToken, true));

                using var deletedRead = await SendDocumentRequest(
                    HttpMethod.Get, documentPath, ownerToken);

                Assert.Equal(
                    HttpStatusCode.NotFound, deletedRead.StatusCode);
            }
            finally
            {
                // Remove only the randomly generated acceptance tenant.
                // Discover document-dependent tables from PostgreSQL.
                await using var cleanup = database.CreateCommand();

                cleanup.CommandText = """
                    DO $cleanup$
                    DECLARE
                        target_tenant text :=
                            current_setting('nexus.acceptance_tenant');
                        item record;
                    BEGIN
                        IF target_tenant !~ '^e102-[0-9a-f]{32}$' THEN
                            RAISE EXCEPTION 'Invalid fixture tenant';
                        END IF;

                        FOR item IN
                            SELECT DISTINCT table_name
                            FROM information_schema.columns
                            WHERE table_schema = 'public'
                              AND column_name = 'document_id'
                              AND table_name IN (
                                  'document_search_indexes',
                                  'document_vector_indexes',
                                  'document_versions',
                                  'outbox_messages'
                              )
                        LOOP
                            EXECUTE format(
                                'DELETE FROM public.%I
                                 WHERE document_id IN
                                 (SELECT id FROM knowledge_documents
                                  WHERE tenant_id = $1)',
                                item.table_name)
                            USING target_tenant;
                        END LOOP;

                        DELETE FROM knowledge_documents
                        WHERE tenant_id = target_tenant;
                    END
                    $cleanup$;
                    """;

                await using (var configureCleanup = database.CreateCommand())
                {
                    configureCleanup.CommandText =
                        "SELECT set_config('nexus.acceptance_tenant', @tenant, false)";

                    configureCleanup.Parameters.AddWithValue(
                        "tenant", fixtureTenant);

                    await configureCleanup.ExecuteScalarAsync();
                }

                await cleanup.ExecuteNonQueryAsync();

                await using var remainingDocuments =
                    database.CreateCommand();

                remainingDocuments.CommandText = """
                    SELECT COUNT(*)
                    FROM knowledge_documents
                    WHERE tenant_id = @tenant
                    """;

                remainingDocuments.Parameters.AddWithValue(
                    "tenant", fixtureTenant);

                Assert.Equal(0L,
                    Convert.ToInt64(
                        await remainingDocuments.ExecuteScalarAsync()));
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