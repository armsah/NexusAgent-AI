using NexusAgent.Application.Search;

namespace NexusAgent.IntegrationTests;

internal sealed class E10AcceptanceEmbeddingProvider
    : ITextEmbeddingProvider
{
    public string ModelId => "e102-acceptance-1536";

    public int Dimensions => 1536;

    public Task<float[]> EmbedAsync(
        string text,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var embedding = new float[Dimensions];
        embedding[0] = 1f;

        return Task.FromResult(embedding);
    }
}