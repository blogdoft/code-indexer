namespace CodeSemanticIndexer;

/// <summary>
/// Base type for well-understood, expected failures that Program.cs maps to a specific
/// <see cref="ExitCode"/> instead of an unhandled-exception stack trace.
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

    public int ExitCode { get; }
}

public sealed class ConfigurationValidationException : CodeSemanticIndexerException
{
    public ConfigurationValidationException(string message)
        : base(message, CodeSemanticIndexer.ExitCode.ConfigurationError)
    {
    }
}

public sealed class InputFileNotFoundException : CodeSemanticIndexerException
{
    public InputFileNotFoundException(string path)
        : base($"Input file not found: '{path}'.", CodeSemanticIndexer.ExitCode.InputFileNotFound)
    {
    }
}

public sealed class InvalidInputFileException : CodeSemanticIndexerException
{
    public InvalidInputFileException(string message)
        : base(message, CodeSemanticIndexer.ExitCode.InvalidInputFile)
    {
    }
}

public sealed class DatabaseUnavailableException : CodeSemanticIndexerException
{
    public DatabaseUnavailableException(string message, Exception inner)
        : base(message, CodeSemanticIndexer.ExitCode.DatabaseError, inner)
    {
    }
}
