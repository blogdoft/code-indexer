namespace CodeSemanticIndexer.Cli;

/// <summary>Which git-forge URL shape to build a project's git_url/git_raw_url with.</summary>
public enum GitHostFlavor
{
    GitHub,
    GitLab,
    ForgejoOrGitea,
}
