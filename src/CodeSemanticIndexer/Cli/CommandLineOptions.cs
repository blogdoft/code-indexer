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

    /// <summary>
    /// <c>--git-remote</c>/<c>--no-git-remote</c>. <see langword="null"/> means unset: when running
    /// interactively and a git repository is detected, the user is prompted; non-interactively, the
    /// project's git_url/git_raw_url are left untouched. <see langword="true"/>/<see langword="false"/>
    /// force that decision and skip the prompt. Only meaningful for <see cref="CliCommand.Index"/>.
    /// </summary>
    public bool? UseGitRemote { get; init; }

    public bool Verbose { get; init; }

    public string? EnvironmentName { get; init; }
}
