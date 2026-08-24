namespace CodeSemanticIndexer.Configuration;

/// <summary>
/// Strongly typed binding of the "Indexing" configuration section.
/// Controls orchestration behavior that is independent of the embedding provider or database.
/// </summary>
public sealed class IndexingOptions
{
    public const string SectionName = "Indexing";

    /// <summary>Number of documents read, embedded and upserted together as one unit of work.</summary>
    public int BatchSize { get; set; } = 32;

    /// <summary>
    /// When true, documents whose embeddingText is missing, empty or whitespace-only are skipped
    /// (logged as a warning) instead of being sent to the embedding provider or failed.
    /// </summary>
    public bool SkipEmptyEmbeddingText { get; set; } = true;

    /// <summary>
    /// When true, a document already indexed under the same id + embedding model with the same
    /// embeddingText content (by SHA-256 hash) is skipped instead of re-embedded.
    /// </summary>
    public bool SkipUnchanged { get; set; } = true;

    /// <summary>
    /// When true, a failure on one document (parse error, embedding error, write error) is logged
    /// and counted, and processing continues with the next document/batch. When false, the first
    /// failure aborts the run with a non-zero exit code.
    /// </summary>
    public bool ContinueOnError { get; set; }

    /// <summary>
    /// When true (default), the "embeddingText" property is removed from the JSON stored in the
    /// metadata column, since it is already preserved verbatim in the dedicated embedding_text column.
    /// </summary>
    public bool StripEmbeddingTextFromMetadata { get; set; } = true;
}
