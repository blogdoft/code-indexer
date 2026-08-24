namespace CodeSemanticIndexer.Configuration;

/// <summary>
/// Strongly typed binding of the "Embeddings" configuration section.
/// Selects and configures exactly one <see cref="Embeddings.IEmbeddingGenerator"/> provider.
/// </summary>
public sealed class EmbeddingOptions
{
    public const string SectionName = "Embeddings";

    /// <summary>One of: OpenAI, OpenAICompatible, Local.</summary>
    public string Provider { get; set; } = string.Empty;

    /// <summary>Model name/identifier passed to the provider (e.g. "text-embedding-3-small", "BAAI/bge-m3").</summary>
    public string Model { get; set; } = string.Empty;

    /// <summary>
    /// Expected vector dimensionality. When set, every generated embedding is validated against it
    /// and a mismatch fails loudly instead of silently truncating/padding. When null, the dimension
    /// observed on the first successful embedding is used and enforced for the remainder of the run.
    /// </summary>
    public int? Dimensions { get; set; }

    /// <summary>Base URL for HTTP providers (OpenAI defaults to the public API; required for OpenAICompatible).</summary>
    public string? BaseUrl { get; set; }

    /// <summary>API key for HTTP providers. Falls back to OPENAI_API_KEY for the OpenAI provider.</summary>
    public string? ApiKey { get; set; }

    /// <summary>Directory containing the ONNX model + tokenizer assets for the Local provider.</summary>
    public string? LocalModelPath { get; set; }

    /// <summary>Whether to L2-normalize generated vectors. Applied at most once, after generation.</summary>
    public bool Normalize { get; set; } = true;

    /// <summary>Maximum number of texts sent to the provider per embedding call.</summary>
    public int BatchSize { get; set; } = 32;

    /// <summary>HTTP request timeout, in seconds, for HTTP-based providers.</summary>
    public int TimeoutSeconds { get; set; } = 60;

    /// <summary>Maximum retry attempts for transient HTTP failures (429/502/503/504/timeouts).</summary>
    public int MaxRetries { get; set; } = 3;
}
