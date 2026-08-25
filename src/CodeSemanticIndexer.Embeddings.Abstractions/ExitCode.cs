namespace CodeSemanticIndexer;

/// <summary>
/// Process exit codes. Kept stable so calling scripts/CI can branch on failure category.
/// </summary>
public static class ExitCode
{
    public const int Success = 0;
    public const int UnhandledError = 1;
    public const int InvalidCommandLine = 2;
    public const int InputFileNotFound = 3;
    public const int InvalidInputFile = 4;
    public const int ConfigurationError = 5;
    public const int EmbeddingProviderError = 6;
    public const int EmbeddingDimensionMismatch = 7;
    public const int DatabaseError = 8;
    public const int Cancelled = 130;
}
