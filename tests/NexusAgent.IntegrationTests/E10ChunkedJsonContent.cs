using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace NexusAgent.IntegrationTests;

internal sealed class E10ChunkedJsonContent : HttpContent
{
    private readonly byte[] _body;

    public E10ChunkedJsonContent(string json)
    {
        _body = Encoding.UTF8.GetBytes(json);

        Headers.ContentType =
            new MediaTypeHeaderValue("application/json");
    }

    protected override bool TryComputeLength(out long length)
    {
        length = 0;
        return false;
    }

    protected override async Task SerializeToStreamAsync(
        Stream stream,
        TransportContext? context)
    {
        const int chunkSize = 4096;

        for (var offset = 0;
             offset < _body.Length;
             offset += chunkSize)
        {
            var count = Math.Min(
                chunkSize,
                _body.Length - offset);

            await stream.WriteAsync(
                _body.AsMemory(offset, count));

            await stream.FlushAsync();
        }
    }
}