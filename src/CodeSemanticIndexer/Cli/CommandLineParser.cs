namespace CodeSemanticIndexer.Cli;

/// <summary>
/// Parses the CLI surface: <c>CodeSemanticIndexer &lt;input.jsonl&gt; [--verbose] [--environment NAME]</c>.
/// </summary>
public static class CommandLineParser
{
    public const string HelpText =
        """
        CodeSemanticIndexer - indexes a semantic-ir.jsonl file into PostgreSQL + pgvector.

        Usage:
          CodeSemanticIndexer <input.jsonl> [options]

        Arguments:
          <input.jsonl>          Path to the JSONL file produced by the code semantic analyzer.

        Options:
          --verbose, -v           Enable verbose (debug) logging.
          --environment, -e NAME  .NET environment name used to load appsettings.{NAME}.json.
          --help, -h               Show this help text.

        Examples:
          CodeSemanticIndexer ./semantic-ir.jsonl
          CodeSemanticIndexer ./semantic-ir.jsonl --verbose
          CodeSemanticIndexer --help
        """;

    public static CommandLineParseResult Parse(IReadOnlyList<string> args)
    {
        string? inputFile = null;
        var verbose = false;
        string? environment = null;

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
            InputFile = inputFile,
            Verbose = verbose,
            EnvironmentName = environment,
        });
    }
}
