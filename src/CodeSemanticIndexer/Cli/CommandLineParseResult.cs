namespace CodeSemanticIndexer.Cli;

/// <summary>
/// Outcome of parsing the CLI arguments. Exactly one of <see cref="ShowHelp"/>,
/// <see cref="Error"/> or <see cref="Options"/> is meaningful for a given result.
/// </summary>
public sealed class CommandLineParseResult
{
    public CommandLineOptions? Options { get; private init; }

    public bool ShowHelp { get; private init; }

    public string? Error { get; private init; }

    public static CommandLineParseResult Success(CommandLineOptions options) =>
        new() { Options = options };

    public static CommandLineParseResult Help() =>
        new() { ShowHelp = true };

    public static CommandLineParseResult Failure(string error) =>
        new() { Error = error };
}
