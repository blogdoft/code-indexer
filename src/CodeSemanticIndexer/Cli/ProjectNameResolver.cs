namespace CodeSemanticIndexer.Cli;

/// <summary>
/// Resolves the project name for one indexing run. An explicitly given name always wins;
/// otherwise the project is detected from the semantic-ir.jsonl file's own location: the name of
/// the nearest ancestor directory containing a ".git" entry (the git repository's folder name), or
/// the input file's containing folder name if no git repository is found.
/// </summary>
public static class ProjectNameResolver
{
    public static string Resolve(string? providedName, string inputFilePath) =>
        !string.IsNullOrWhiteSpace(providedName) ? providedName.Trim() : DetectFromPath(inputFilePath);

    public static string DetectFromPath(string inputFilePath)
    {
        var startDirectory = Path.GetDirectoryName(Path.GetFullPath(inputFilePath));
        var immediateFolder = new DirectoryInfo(startDirectory ?? Directory.GetCurrentDirectory());

        for (var directory = immediateFolder; directory is not null; directory = directory.Parent)
        {
            if (IsGitRepositoryRoot(directory.FullName))
            {
                return directory.Name;
            }
        }

        return immediateFolder.Name;
    }

    private static bool IsGitRepositoryRoot(string directoryPath)
    {
        var gitPath = Path.Combine(directoryPath, ".git");
        return Directory.Exists(gitPath) || File.Exists(gitPath);
    }
}
