using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NexusAgent.Api.Security;
using Xunit;

namespace NexusAgent.IntegrationTests;

public sealed class E10KestrelRequestSizeTests
{
    [Theory]
    [InlineData("application/json", 65535, false, 200)]
    [InlineData("application/json", 65536, false, 200)]
    [InlineData("application/json", 65537, false, 413)]
    [InlineData("application/json", 65537, true, 413)]
    [InlineData("application/json", 65536, true, 413)]
    [InlineData("application/json", 64512, true, 200)]
    [InlineData("application/json", 32768, true, 200)]
    [InlineData("application/problem+json", 65537, false, 413)]
    [InlineData("application/octet-stream", 11534336, false, 200)]
    [InlineData("application/octet-stream", 11534337, false, 413)]
    [InlineData("application/octet-stream", 11534337, true, 413)]
    public async Task RealKestrelEnforcesRequestSize(
        string contentType,
        int bodyBytes,
        bool chunked,
        int expectedStatus)
    {
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions
            {
                EnvironmentName = "Production"
            });

        builder.WebHost.ConfigureKestrel(options =>
        {
            RequestSizePolicy.Configure(options);

            options.Listen(IPAddress.Loopback, 0);
        });

        await using var app = builder.Build();

        app.Use(RequestSizePolicy.EnforceAsync);

        var completedHandlers = 0;

        app.MapPost("/api/transport-acceptance",
            async (HttpContext context) =>
            {
                await context.Request.Body.CopyToAsync(
                    Stream.Null,
                    context.RequestAborted);

                Interlocked.Increment(ref completedHandlers);

                return Results.Ok();
            });

        await app.StartAsync();

        try
        {
            var server = app.Services.GetRequiredService<IServer>();

            var addresses = server.Features.Get<IServerAddressesFeature>()
                ?? throw new InvalidOperationException(
                    "Kestrel addresses unavailable.");

            using var client = new HttpClient(
                new HttpClientHandler
                {
                    UseProxy = false,
                    AllowAutoRedirect = false
                })
            {
                BaseAddress = new Uri(addresses.Addresses.Single()),
                Timeout = TimeSpan.FromSeconds(30)
            };

            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                "/api/transport-acceptance");

            request.Version = HttpVersion.Version11;

            request.VersionPolicy =
                HttpVersionPolicy.RequestVersionExact;

            request.Content = chunked
                ? new UnknownLengthContent(bodyBytes)
                : new ByteArrayContent(new byte[bodyBytes]);

            request.Content.Headers.ContentType =
                new MediaTypeHeaderValue(contentType);

            if (chunked)
                request.Headers.TransferEncodingChunked = true;

            using var response = await client.SendAsync(request);

            Assert.Equal(
                expectedStatus,
                (int)response.StatusCode);

            Assert.Equal(
                expectedStatus == 200 ? 1 : 0,
                Volatile.Read(ref completedHandlers));
        }
        finally
        {
            await app.StopAsync();
        }
    }

    [Fact]
    public void KestrelLimitsAreExplicitAndBounded()
    {
        var options =
            new Microsoft.AspNetCore.Server.Kestrel.Core
                .KestrelServerOptions();

        RequestSizePolicy.Configure(options);

        Assert.Equal(
            11L * 1024 * 1024,
            options.Limits.MaxRequestBodySize);

        Assert.Equal(
            32 * 1024,
            options.Limits.MaxRequestHeadersTotalSize);

        Assert.Equal(
            100,
            options.Limits.MaxRequestHeaderCount);

        Assert.Equal(
            TimeSpan.FromSeconds(15),
            options.Limits.RequestHeadersTimeout);

        Assert.Equal(
            TimeSpan.FromMinutes(2),
            options.Limits.KeepAliveTimeout);
    }

    private sealed class UnknownLengthContent(int size)
        : HttpContent
    {
        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }

        protected override async Task SerializeToStreamAsync(
            Stream stream,
            TransportContext? context)
        {
            var buffer = new byte[8192];
            var remaining = size;

            while (remaining > 0)
            {
                var count = Math.Min(remaining, buffer.Length);

                await stream.WriteAsync(
                    buffer.AsMemory(0, count));

                remaining -= count;
            }
        }
    }
}