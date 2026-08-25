namespace CodeSemanticIndexer.Persistence;

/// <summary>
/// One row of the code_documents table: a semantic document, its embedding vector, and enough
/// filter columns to query without unpacking JSONB, alongside the full original document as
/// metadata. <see cref="DocumentId"/> is the business identifier assigned by the upstream
/// static-analysis tool (semantic-ir.jsonl's "id") - it is not the table's primary key (that is a
/// database-generated bigint), only a column enforced unique together with
/// <see cref="EmbeddingModelId"/>. <see cref="ProjectId"/> is the same for every record in one
/// indexing run - see <see cref="ProjectRecord"/>.
/// </summary>
public sealed record CodeDocumentRecord(
    string DocumentId,
    long EmbeddingModelId,
    string? SchemaVersion,
    string Kind,
    string? Language,
    long ProjectId,
    string? Namespace,
    string? TypeName,
    string? Member,
    string? SourceFile,
    string? SourceHash,
    DateTimeOffset? AnalyzedAt,
    string EmbeddingText,
    string EmbeddingTextHash,
    ReadOnlyMemory<float> Embedding,
    string EmbeddingProvider,
    int EmbeddingDimensions,
    string MetadataJson,
    DateTimeOffset IndexedAt);
