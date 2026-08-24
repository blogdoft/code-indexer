namespace CodeSemanticIndexer.Cli;

/// <summary>
/// Parsed command line arguments for the indexer CLI.
/// </summary>
public sealed class CommandLineOptions
{
    public required string InputFile { get; init; }

    public bool Verbose { get; init; }

    public string? EnvironmentName { get; init; }
}
