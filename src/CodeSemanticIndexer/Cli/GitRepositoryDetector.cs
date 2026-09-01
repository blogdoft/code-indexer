namespace CodeSemanticIndexer.Cli;

/// <summary>
/// Detects the git repository (if any) containing an input file, and reads its "origin" remote URL
/// and current branch directly off disk - no git executable or library dependency, matching
/// <see cref="ProjectNameResolver"/>'s existence-only detection style. Only a directory ".git" is
/// treated as usable; a ".git" *file* (a worktree or submodule pointer) is a known limitation - it is
/// not followed, so such repositories are reported with no remote/branch.
/// </summary>
public static class GitRepositoryDetector
{
    public static GitRepositoryInfo? Detect(string inputFilePath)
    {
        var startDirectory = Path.GetDirectoryName(Path.GetFullPath(inputFilePath));

        for (var directory = new DirectoryInfo(startDirectory ?? Directory.GetCurrentDirectory());
             directory is not null;
             directory = directory.Parent)
        {
            var gitPath = Path.Combine(directory.FullName, ".git");

            if (Directory.Exists(gitPath))
            {
                return new GitRepositoryInfo(directory.FullName, ReadOriginUrl(gitPath), ReadCurrentBranch(gitPath));
            }

            if (File.Exists(gitPath))
            {
                return new GitRepositoryInfo(directory.FullName, remoteUrl: null, branch: null);
            }
        }

        return null;
    }

    private static string? ReadOriginUrl(string gitDirectoryPath)
    {
        var configPath = Path.Combine(gitDirectoryPath, "config");
        if (!File.Exists(configPath))
        {
            return null;
        }

        var inOriginSection = false;
        foreach (var line in File.ReadLines(configPath))
        {
            var trimmed = line.Trim();

            if (trimmed.StartsWith('[') && trimmed.EndsWith(']'))
            {
                inOriginSection = trimmed.Equals("[remote \"origin\"]", StringComparison.OrdinalIgnoreCase);
                continue;
            }

            if (inOriginSection && trimmed.StartsWith("url", StringComparison.OrdinalIgnoreCase))
            {
                var separator = trimmed.IndexOf('=');
                if (separator > 0)
                {
                    return trimmed[(separator + 1)..].Trim();
                }
            }
        }

        return null;
    }

    private static string? ReadCurrentBranch(string gitDirectoryPath)
    {
        var headPath = Path.Combine(gitDirectoryPath, "HEAD");
        if (!File.Exists(headPath))
        {
            return null;
        }

        var content = File.ReadAllText(headPath).Trim();
        const string RefPrefix = "ref: refs/heads/";
        return content.StartsWith(RefPrefix, StringComparison.Ordinal) ? content[RefPrefix.Length..] : null;
    }
}
