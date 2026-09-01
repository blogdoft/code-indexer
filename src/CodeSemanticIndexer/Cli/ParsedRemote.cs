namespace CodeSemanticIndexer.Cli;

/// <summary>
/// A git remote URL broken into the parts needed to build a web/raw URL: the host, every path
/// segment before the repository name joined by "/" (so nested groups, e.g. GitLab subgroups, are
/// preserved), and the repository name itself (".git" suffix already stripped).
/// </summary>
public readonly record struct ParsedRemote(string host, string ownerPath, string repositoryName);
