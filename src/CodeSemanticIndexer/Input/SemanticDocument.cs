using System.Text.Json;

namespace CodeSemanticIndexer.Input;

/// <summary>
/// Minimal envelope over one line of a semantic-ir.jsonl file. Only the fields the indexer
/// itself needs to make decisions (routing, change detection, filter columns) are surfaced as
/// properties; everything else - including fields introduced by future document kinds - travels
/// verbatim in <see cref="RawDocument"/> and is preserved as metadata JSONB.
/// </summary>
public sealed class SemanticDocument
{
    /// <summary>1-based line number in the source file. Used for diagnostics only.</summary>
    public required long LineNumber { get; init; }

    public required string Id { get; init; }

    /// <summary>Document discriminator, e.g. "type" or "method". Not assumed to be a closed set.</summary>
    public required string Kind { get; init; }

    public required string Project { get; init; }

    public string? Namespace { get; init; }

    public string? Language { get; init; }

    /// <summary>
    /// Fully-qualified declaring/described type name: MethodDocument.type for methods,
    /// TypeDocument.fullName for types. Null for document kinds that carry neither.
    /// </summary>
    public string? TypeName { get; init; }

    /// <summary>MethodDocument.member. Null for non-method documents.</summary>
    public string? Member { get; init; }

    public string? SourceFile { get; init; }

    public string? SourceHash { get; init; }

    public DateTimeOffset? AnalyzedAt { get; init; }

    public string? SchemaVersion { get; init; }

    /// <summary>
    /// Text to be sent to the embedding provider. Never present means the same as empty for
    /// indexing purposes; both are handled by <see cref="Configuration.IndexingOptions.SkipEmptyEmbeddingText"/>.
    /// </summary>
    public string EmbeddingText { get; init; } = string.Empty;

    /// <summary>The full, original JSON object for this line, preserved for metadata persistence.</summary>
    public required JsonElement RawDocument { get; init; }
}
