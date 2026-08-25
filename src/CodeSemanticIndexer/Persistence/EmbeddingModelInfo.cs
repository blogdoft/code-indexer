namespace CodeSemanticIndexer.Persistence;

/// <summary>
/// Identifies the exact embedding space a vector belongs to. Two vectors are only ever comparable
/// if they share the same numeric embedding_models.id (assigned by the database, not computed
/// client-side); the RAG API that later queries this data must embed its questions with the same
/// provider/model/dimensions/normalization to get meaningful results.
/// </summary>
public sealed record EmbeddingModelInfo(
    string Provider,
    string Model,
    int Dimensions,
    bool Normalized);
