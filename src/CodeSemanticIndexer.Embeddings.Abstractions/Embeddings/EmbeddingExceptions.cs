namespace CodeSemanticIndexer.Embeddings;

/// <summary>
/// The embedding provider could not be reached or returned an error, after retries where
/// applicable. Always carries whether the failure looked transient (for logging/diagnostics);
/// retries themselves already happened, if warranted, before this is thrown.
/// </summary>
public class EmbeddingGenerationException : CodeSemanticIndexerException
{
    public EmbeddingGenerationException(string message, bool wasTransient)
        : base(message, CodeSemanticIndexer.ExitCode.EmbeddingProviderError)
    {
        WasTransient = wasTransient;
    }

    public EmbeddingGenerationException(string message, bool wasTransient, Exception inner)
        : base(message, CodeSemanticIndexer.ExitCode.EmbeddingProviderError, inner)
    {
        WasTransient = wasTransient;
    }

    protected EmbeddingGenerationException(string message, int exitCode) : base(message, exitCode)
    {
    }

    protected EmbeddingGenerationException(string message, int exitCode, Exception innerException) : base(message, exitCode, innerException)
    {
    }

    public bool WasTransient { get; }
}

/// <summary>
/// A provider returned a vector whose dimensionality did not match the configured or
/// previously-observed dimensionality for this model. Never truncated/padded/silently accepted.
/// </summary>
public sealed class EmbeddingDimensionMismatchException : CodeSemanticIndexerException
{
    public EmbeddingDimensionMismatchException(string provider, string model, int expected, int actual)
        : base(
            $"Embedding dimension mismatch for provider '{provider}', model '{model}': expected {expected}, got {actual}.",
            CodeSemanticIndexer.ExitCode.EmbeddingDimensionMismatch)
    {
    }

    private EmbeddingDimensionMismatchException(string message, int exitCode) : base(message, exitCode)
    {
    }

    private EmbeddingDimensionMismatchException(string message, int exitCode, Exception innerException) : base(message, exitCode, innerException)
    {
    }
}
