using Microsoft.AspNetCore.Server.Kestrel.Core;

namespace NexusAgent.Api.Security;

public static class RequestSizePolicy
{
    public const long MaxRequestBodyBytes = 11L * 1024 * 1024;

    public const long MaxJsonBodyBytes = 64L * 1024;

    public const int MaxRequestHeaderBytes = 32 * 1024;

    public static void Configure(KestrelServerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        options.Limits.MaxRequestBodySize = MaxRequestBodyBytes;

        options.Limits.MaxRequestHeadersTotalSize =
            MaxRequestHeaderBytes;

        options.Limits.MaxRequestHeaderCount = 100;

        options.Limits.RequestHeadersTimeout =
            TimeSpan.FromSeconds(15);

        options.Limits.KeepAliveTimeout =
            TimeSpan.FromMinutes(2);
    }

    public static async Task EnforceAsync(
        HttpContext context,
        RequestDelegate next)
    {
        if (!context.Request.Path.StartsWithSegments("/api"))
        {
            await next(context);
            return;
        }

        var mediaType = context.Request.ContentType?
            .Split(';', 2)[0].Trim();

        var isJson =
            string.Equals(
                mediaType,
                "application/json",
                StringComparison.OrdinalIgnoreCase) ||
            (mediaType?.EndsWith(
                "+json",
                StringComparison.OrdinalIgnoreCase) ?? false);

        var limit = isJson
            ? MaxJsonBodyBytes
            : MaxRequestBodyBytes;

        if (context.Request.ContentLength > limit)
        {
            context.Response.StatusCode =
                StatusCodes.Status413PayloadTooLarge;

            context.Response.Headers.CacheControl = "no-store";

            return;
        }

        var feature = context.Features.Get<
            Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();

        if (feature is not null && !feature.IsReadOnly)
        {
            feature.MaxRequestBodySize =
                Math.Min(
                    feature.MaxRequestBodySize ?? limit,
                    limit);
        }

        await next(context);
    }
}