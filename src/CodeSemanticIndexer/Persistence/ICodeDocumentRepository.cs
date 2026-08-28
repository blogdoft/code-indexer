namespace CodeSemanticIndexer.Persistence;

/// <summary>
/// Persists semantic documents and their embeddings to PostgreSQL + pgvector. The rest of the
/// application never issues SQL directly.
/// </summary>
public interface ICodeDocumentRepository
{
    /// <summary>Applies any pending schema migrations. Safe to call on every run.</summary>
    Task EnsureSchemaAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Idempotently registers (or fetches) the embedding model this run is using, returning its
    /// database-generated numeric id - the value every <see cref="CodeDocumentRecord.embeddingModelId"/>
    /// in this run must reference. The first time a given model is registered, this also creates a
    /// partial HNSW index on code_documents scoped to that model's id and cast to its fixed
    /// dimensions - see README.md "pgvector indexing strategy".
    /// </summary>
    Task<long> EnsureEmbeddingModelAsync(EmbeddingModelInfo model, CancellationToken cancellationToken = default);

    /// <summary>
    /// Looks up the stored change-detection hashes (<see cref="ExistingDocumentHash"/>) for each of
    /// the given document ids under the given embedding model, so the caller can skip re-embedding
    /// and re-writing unchanged documents. Ids not yet present in the database are simply absent
    /// from the result.
    /// </summary>
    Task<IReadOnlyDictionary<string, ExistingDocumentHash>> GetExistingDocumentHashesAsync(
        IReadOnlyCollection<string> documentIds,
        long embeddingModelId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Upserts a batch of documents in a single transaction, keyed on (document_id, embedding_model_id).
    /// Running the same batch twice never creates duplicate rows.
    /// </summary>
    Task UpsertBatchAsync(
        IReadOnlyCollection<CodeDocumentRecord> records,
        CancellationToken cancellationToken = default);
}
