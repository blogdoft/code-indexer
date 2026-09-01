namespace CodeSemanticIndexer.Cli;

/// <summary>
/// Parses the CLI surface:
/// <c>CodeSemanticIndexer &lt;input.jsonl&gt; [--project NAME] [--verbose] [--environment NAME]</c>,
/// <c>CodeSemanticIndexer list-projects [--verbose] [--environment NAME]</c>, and
/// <c>CodeSemanticIndexer migrate [--verbose] [--environment NAME]</c>.
/// </summary>
public static class CommandLineParser
{
    public const string HelpText =
        """
        CodeSemanticIndexer - indexes a semantic-ir.jsonl file into PostgreSQL + pgvector.

        Usage:
          CodeSemanticIndexer <input.jsonl> [options]
          CodeSemanticIndexer list-projects [options]
          CodeSemanticIndexer migrate [options]

        Arguments:
          <input.jsonl>          Path to the JSONL file produced by the code semantic analyzer.

        Commands:
          list-projects           List every project currently stored in the database.
          migrate                 Apply pending schema migrations and exit - does not index anything.

        Options:
          --project, -p NAME      Project this run's documents belong to. If omitted, you are
                                   prompted for one; leaving the prompt blank (or running
                                   non-interactively) detects it from the git repository name (or
                                   folder name) of the input file. Ignored by list-projects/migrate.
          --git-remote             Register the input file's git repository URL with the project
                                   without prompting. Ignored by list-projects/migrate.
          --no-git-remote          Never register a git repository URL, without prompting. Ignored
                                   by list-projects/migrate.
          --verbose, -v            Enable verbose (debug) logging.
          --environment, -e NAME  .NET environment name used to load appsettings.{NAME}.json.
          --help, -h               Show this help text.

        Examples:
          CodeSemanticIndexer ./semantic-ir.jsonl
          CodeSemanticIndexer ./semantic-ir.jsonl --project MyApp
          CodeSemanticIndexer ./semantic-ir.jsonl --git-remote
          CodeSemanticIndexer ./semantic-ir.jsonl --verbose
          CodeSemanticIndexer list-projects
          CodeSemanticIndexer migrate
          CodeSemanticIndexer --help
        """;

    public static CommandLineParseResult Parse(IReadOnlyList<string> args)
    {
        if (args.Count > 0 && string.Equals(args[0], "list-projects", StringComparison.OrdinalIgnoreCase))
        {
            return ParseSimpleCommand(args, CliCommand.ListProjects, "list-projects");
        }

        if (args.Count > 0 && string.Equals(args[0], "migrate", StringComparison.OrdinalIgnoreCase))
        {
            return ParseSimpleCommand(args, CliCommand.Migrate, "migrate");
        }

        return ParseIndex(args);
    }

    /// <summary>Parses a command that only ever takes <c>--verbose</c>/<c>--environment</c> - currently <c>list-projects</c> and <c>migrate</c>.</summary>
    private static CommandLineParseResult ParseSimpleCommand(IReadOnlyList<string> args, CliCommand command, string commandName)
    {
        var verbose = false;
        string? environment = null;

        for (var i = 1; i < args.Count; i++)
        {
            var arg = args[i];

            switch (arg)
            {
                case "--help":
                case "-h":
                case "-?":
                    return CommandLineParseResult.Help();

                case "--verbose":
                case "-v":
                    verbose = true;
                    break;

                case "--environment":
                case "-e":
                    if (i + 1 >= args.Count)
                    {
                        return CommandLineParseResult.Failure($"Missing value for '{arg}'.");
                    }

                    environment = args[++i];
                    break;

                default:
                    return CommandLineParseResult.Failure($"Unknown option for '{commandName}': '{arg}'.");
            }
        }

        return CommandLineParseResult.Success(new CommandLineOptions
        {
            Command = command,
            Verbose = verbose,
            EnvironmentName = environment,
        });
    }

    private static CommandLineParseResult ParseIndex(IReadOnlyList<string> args)
    {
        string? inputFile = null;
        var verbose = false;
        string? environment = null;
        string? project = null;
        bool? useGitRemote = null;

        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];

            switch (arg)
            {
                case "--help":
                case "-h":
                case "-?":
                    return CommandLineParseResult.Help();

                case "--verbose":
                case "-v":
                    verbose = true;
                    break;

                case "--environment":
                case "-e":
                    if (i + 1 >= args.Count)
                    {
                        return CommandLineParseResult.Failure($"Missing value for '{arg}'.");
                    }

                    environment = args[++i];
                    break;

                case "--project":
                case "-p":
                    if (i + 1 >= args.Count)
                    {
                        return CommandLineParseResult.Failure($"Missing value for '{arg}'.");
                    }

                    project = args[++i];
                    break;

                case "--git-remote":
                    if (useGitRemote == false)
                    {
                        return CommandLineParseResult.Failure("'--git-remote' and '--no-git-remote' cannot both be given.");
                    }

                    useGitRemote = true;
                    break;

                case "--no-git-remote":
                    if (useGitRemote == true)
                    {
                        return CommandLineParseResult.Failure("'--git-remote' and '--no-git-remote' cannot both be given.");
                    }

                    useGitRemote = false;
                    break;

                default:
                    if (arg.StartsWith('-'))
                    {
                        return CommandLineParseResult.Failure($"Unknown option: '{arg}'.");
                    }

                    if (inputFile is not null)
                    {
                        return CommandLineParseResult.Failure(
                            $"Unexpected extra argument: '{arg}'. Only one input file may be specified.");
                    }

                    inputFile = arg;
                    break;
            }
        }

        if (inputFile is null)
        {
            return CommandLineParseResult.Failure("Missing required argument: <input.jsonl>.");
        }

        return CommandLineParseResult.Success(new CommandLineOptions
        {
            Command = CliCommand.Index,
            InputFile = inputFile,
            ProjectName = project,
            UseGitRemote = useGitRemote,
            Verbose = verbose,
            EnvironmentName = environment,
        });
    }
}
