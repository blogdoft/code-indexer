namespace CodeSemanticIndexer.Embeddings;

/// <summary>One embedding vector plus the provenance needed to keep query-time and index-time vectors compatible.</summary>
public sealed record EmbeddingResult(
    ReadOnlyMemory<float> vector,
    string provider,
    string model,
    int dimensions);
