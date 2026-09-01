namespace CodeSemanticIndexer.Cli;

/// <summary>The action a parsed command line invokes.</summary>
public enum CliCommand
{
    /// <summary>Index a semantic-ir.jsonl file.</summary>
    Index,

    /// <summary>List every project currently stored in the database.</summary>
    ListProjects,

    /// <summary>Apply pending schema migrations and exit, without indexing anything.</summary>
    Migrate,
}
