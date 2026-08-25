namespace CodeSemanticIndexer.Embeddings;

/// <summary>
/// Turns plain text (a document's embeddingText - never the full JSON document) into vectors.
/// The rest of the application depends only on this interface, never on a concrete provider.
/// </summary>
public interface IEmbeddingGenerator
{
    string Provider { get; }

    string Model { get; }

    /// <summary>
    /// Generates one embedding per input text, preserving order: result[i] corresponds to texts[i].
    /// Implementations may batch internally up to their provider's limits; callers should still
    /// respect <see cref="Configuration.EmbeddingOptions.BatchSize"/> when choosing how many texts
    /// to pass per call.
    /// </summary>
    Task<IReadOnlyList<EmbeddingResult>> GenerateAsync(
        IReadOnlyList<string> texts,
        CancellationToken cancellationToken = default);
}
