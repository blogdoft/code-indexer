namespace CodeSemanticIndexer.Cli;

/// <summary>
/// What <see cref="GitRepositoryDetector"/> could determine about the git repository containing an
/// input file. <see cref="RemoteUrl"/> and <see cref="Branch"/> are independently nullable - callers
/// should only offer to register the repository's URL when both are present.
/// </summary>
public sealed record GitRepositoryInfo(string repositoryRoot, string? remoteUrl, string? branch);
