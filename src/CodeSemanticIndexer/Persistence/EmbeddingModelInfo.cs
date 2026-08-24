namespace CodeSemanticIndexer.Persistence;

/// <summary>
/// Identifies the exact embedding space a vector belongs to. Two vectors are only ever comparable
/// if they share the same <see cref="Id"/>; the RAG API that later queries this data must embed
/// its questions with the same provider/model/dimensions/normalization to get meaningful results.
/// </summary>
public sealed record EmbeddingModelInfo(
    string Id,
    string Provider,
    string Model,
    int Dimensions,
    bool Normalized)
{
    /// <summary>Deterministic id used both as the embedding_models primary key and the
    /// code_documents.embedding_model foreign key value.</summary>
    public static string ComputeId(string provider, string model, int dimensions) =>
        $"{provider.ToLowerInvariant()}:{model}:{dimensions}d";
}
