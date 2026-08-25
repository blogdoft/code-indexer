namespace CodeSemanticIndexer.Cli;

/// <summary>
/// Parsed command line arguments for the indexer CLI.
/// </summary>
public sealed class CommandLineOptions
{
    public required CliCommand Command { get; init; }

    /// <summary>Required when <see cref="Command"/> is <see cref="CliCommand.Index"/>; unused otherwise.</summary>
    public string? InputFile { get; init; }

    /// <summary>
    /// Project name given via <c>--project</c>/<c>-p</c>. Only meaningful for <see cref="CliCommand.Index"/>;
    /// when absent the CLI prompts for one, falling back to git/folder detection.
    /// </summary>
    public string? ProjectName { get; init; }

    public bool Verbose { get; init; }

    public string? EnvironmentName { get; init; }
}
