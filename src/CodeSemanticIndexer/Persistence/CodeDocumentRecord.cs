namespace CodeSemanticIndexer.Persistence;

/// <summary>
/// One row of the code_documents table: a semantic document, its embedding vector, and enough
/// filter columns to query without unpacking JSONB, alongside the full original document as
/// metadata.
/// </summary>
public sealed record CodeDocumentRecord(
    string Id,
    string EmbeddingModelId,
    string? SchemaVersion,
    string Kind,
    string? Language,
    string Project,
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
