namespace CodeSemanticIndexer.Cli;

/// <summary>
/// Builds a project's git_url (web UI "blob" base) and git_raw_url (raw-content base) for a given
/// branch, in the shape used by GitHub, GitLab, or Forgejo/Gitea.
/// </summary>
public static class GitHostUrlBuilder
{
    /// <summary>
    /// Infers the URL shape from a well-known public host. Returns <see langword="null"/> for any
    /// other host (typically a self-hosted instance) - the caller must ask which shape to use.
    /// </summary>
    public static GitHostFlavor? InferFlavor(string host) => host.ToLowerInvariant() switch
    {
        "github.com" => GitHostFlavor.GitHub,
        "gitlab.com" => GitHostFlavor.GitLab,
        _ => null,
    };

    public static (string GitUrl, string GitRawUrl) BuildUrls(ParsedRemote remote, string branch, GitHostFlavor flavor)
    {
        var owner = remote.ownerPath;
        var repo = remote.repositoryName;

        return flavor switch
        {
            GitHostFlavor.GitHub => (
                $"https://github.com/{owner}/{repo}/blob/{branch}",
                $"https://raw.githubusercontent.com/{owner}/{repo}/{branch}"),

            GitHostFlavor.GitLab => (
                $"https://{remote.host}/{owner}/{repo}/-/blob/{branch}",
                $"https://{remote.host}/{owner}/{repo}/-/raw/{branch}"),

            GitHostFlavor.ForgejoOrGitea => (
                $"https://{remote.host}/{owner}/{repo}/src/branch/{branch}",
                $"https://{remote.host}/{owner}/{repo}/raw/branch/{branch}"),

            _ => throw new ArgumentOutOfRangeException(nameof(flavor), flavor, null),
        };
    }
}
