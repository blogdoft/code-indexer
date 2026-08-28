namespace CodeSemanticIndexer;

/// <summary>The input file passed on the command line does not exist.</summary>
public sealed class InputFileNotFoundException : CodeSemanticIndexerException
{
    public InputFileNotFoundException(string path)
        : base($"Input file not found: '{path}'.", CodeSemanticIndexer.ExitCode.InputFileNotFound)
    {
    }

    private InputFileNotFoundException(string message, int exitCode) : base(message, exitCode)
    {
    }

    private InputFileNotFoundException(string message, int exitCode, Exception innerException) : base(message, exitCode, innerException)
    {
    }
}

/// <summary>The input file could not be parsed as JSON Lines, or a document was missing a required field.</summary>
public sealed class InvalidInputFileException : CodeSemanticIndexerException
{
    public InvalidInputFileException(string message)
        : base(message, CodeSemanticIndexer.ExitCode.InvalidInputFile)
    {
    }

    private InvalidInputFileException(string message, int exitCode) : base(message, exitCode)
    {
    }

    private InvalidInputFileException(string message, int exitCode, Exception innerException) : base(message, exitCode, innerException)
    {
    }
}

/// <summary>PostgreSQL could not be reached, or a database operation failed.</summary>
public sealed class DatabaseUnavailableException : CodeSemanticIndexerException
{
    public DatabaseUnavailableException(string message, Exception inner)
        : base(message, CodeSemanticIndexer.ExitCode.DatabaseError, inner)
    {
    }

    private DatabaseUnavailableException(string message, int exitCode) : base(message, exitCode)
    {
    }

    private DatabaseUnavailableException(string message, int exitCode, Exception innerException) : base(message, exitCode, innerException)
    {
    }
}
