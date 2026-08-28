using CodeSemanticIndexer.Embeddings;
using System.Security.Cryptography;
using System.Text;

namespace CodeSemanticIndexer.Tests.Embeddings;

/// <summary>
/// Deterministic in-memory <see cref="IEmbeddingGenerator"/> for unit tests: the same text always
/// produces the same vector, and no network/model runtime is involved.
/// </summary>
public sealed class FakeEmbeddingGenerator : IEmbeddingGenerator
{
    public string Provider { get; init; } = "Fake";

    public string Model { get; init; } = "fake-model";

    public int Dimensions { get; init; } = 4;

    public int CallCount { get; private set; }

    public List<IReadOnlyList<string>> Calls { get; } = [];

    public Exception? ThrowOnNextCall { get; set; }

    public Task<IReadOnlyList<EmbeddingResult>> GenerateAsync(
        IReadOnlyList<string> texts, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        CallCount++;
        Calls.Add(texts);

        if (ThrowOnNextCall is { } ex)
        {
            ThrowOnNextCall = null;
            throw ex;
        }

        IReadOnlyList<EmbeddingResult> results = texts
            .Select(text => new EmbeddingResult(DeterministicVector(text), Provider, Model, Dimensions))
            .ToList();

        return Task.FromResult(results);
    }

    private float[] DeterministicVector(string text)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(text));
        var vector = new float[Dimensions];
        for (var i = 0; i < Dimensions; i++)
        {
            vector[i] = hash[i % hash.Length] / 255f;
        }

        return vector;
    }
}
