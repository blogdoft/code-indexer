namespace CodeSemanticIndexer.Persistence;

/// <summary>
/// The change-detection signals already stored for one (document_id, embedding_model_id) row, as
/// returned by <see cref="ICodeDocumentRepository.GetExistingDocumentHashesAsync"/>. <see cref="SourceHash"/>
/// is the upstream static-analysis tool's hash of the source file a document was extracted from -
/// preferred for change detection because it is cheap to compare and shared by every document from
/// the same file; <see cref="EmbeddingTextHash"/> (SHA-256 of embeddingText) is the fallback for
/// documents that carry no source hash. See README.md "Change detection".
/// </summary>
public sealed record ExistingDocumentHash(string EmbeddingTextHash, string? SourceHash);
