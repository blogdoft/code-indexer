namespace CodeSemanticIndexer.Persistence;

/// <summary>
/// One row of the code_documents table: a semantic document, its embedding vector, and enough
/// filter columns to query without unpacking JSONB, alongside the full original document as
/// metadata. <see cref="documentId"/> is the business identifier assigned by the upstream
/// static-analysis tool (semantic-ir.jsonl's "id") - it is not the table's primary key (that is a
/// database-generated bigint), only a column enforced unique together with
/// <see cref="embeddingModelId"/>. <see cref="projectId"/> is the same for every record in one
/// indexing run - see <see cref="ProjectRecord"/>.
/// </summary>
public sealed record CodeDocumentRecord(
    string documentId,
    long embeddingModelId,
    string? schemaVersion,
    string kind,
    string? language,
    long projectId,
    string? @namespace,
    string? typeName,
    string? member,
    string? sourceFile,
    string? sourceHash,
    DateTimeOffset? analyzedAt,
    string embeddingText,
    string embeddingTextHash,
    ReadOnlyMemory<float> embedding,
    string embeddingProvider,
    int embeddingDimensions,
    string metadataJson,
    DateTimeOffset indexedAt);
