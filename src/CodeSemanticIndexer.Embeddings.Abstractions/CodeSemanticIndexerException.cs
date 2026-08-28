namespace CodeSemanticIndexer;

/// <summary>
/// Base type for well-understood, expected failures that Program.cs maps to a specific
/// <see cref="ExitCode"/> instead of an unhandled-exception stack trace. Lives in this assembly
/// (rather than the main CLI project) because every embedding provider module needs to throw
/// <see cref="ConfigurationValidationException"/>, and modules only ever depend on this one.
/// </summary>
public abstract class CodeSemanticIndexerException : Exception
{
    protected CodeSemanticIndexerException(string message, int exitCode)
        : base(message)
    {
        ExitCode = exitCode;
    }

    protected CodeSemanticIndexerException(string message, int exitCode, Exception innerException)
        : base(message, innerException)
    {
        ExitCode = exitCode;
    }

    public CodeSemanticIndexerException() : base()
    {
    }

    public CodeSemanticIndexerException(string? message) : base(message)
    {
    }

    public CodeSemanticIndexerException(string? message, Exception? innerException) : base(message, innerException)
    {
    }

    public int ExitCode { get; }
}

/// <summary>Configuration was missing, contradictory, or referenced an unknown embedding provider.</summary>
public sealed class ConfigurationValidationException : CodeSemanticIndexerException
{
    public ConfigurationValidationException(string message)
        : base(message, CodeSemanticIndexer.ExitCode.ConfigurationError)
    {
    }

    private ConfigurationValidationException(string message, int exitCode) : base(message, exitCode)
    {
    }

    private ConfigurationValidationException(string message, int exitCode, Exception innerException) : base(message, exitCode, innerException)
    {
    }
}
