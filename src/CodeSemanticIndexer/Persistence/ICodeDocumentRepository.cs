namespace CodeSemanticIndexer.Persistence;

/// <summary>
/// Persists semantic documents and their embeddings to PostgreSQL + pgvector. The rest of the
/// application never issues SQL directly.
/// </summary>
public interface ICodeDocumentRepository
{
    /// <summary>Applies any pending schema migrations. Safe to call on every run.</summary>
    Task EnsureSchemaAsync(CancellationToken cancellationToken = default);

    /// <summary>Idempotently registers (or fetches) the embedding model this run is using.</summary>
    Task EnsureEmbeddingModelAsync(EmbeddingModelInfo model, CancellationToken cancellationToken = default);

    /// <summary>
    /// Looks up the stored embedding_text_hash for each of the given document ids under the given
    /// embedding model, so the caller can skip re-embedding unchanged documents. Ids not yet
    /// present in the database are simply absent from the result.
    /// </summary>
    Task<IReadOnlyDictionary<string, string>> GetExistingEmbeddingTextHashesAsync(
        IReadOnlyCollection<string> ids,
        string embeddingModelId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Upserts a batch of documents in a single transaction, keyed on (id, embedding_model).
    /// Running the same batch twice never creates duplicate rows.
    /// </summary>
    Task UpsertBatchAsync(
        IReadOnlyCollection<CodeDocumentRecord> records,
        CancellationToken cancellationToken = default);
}
