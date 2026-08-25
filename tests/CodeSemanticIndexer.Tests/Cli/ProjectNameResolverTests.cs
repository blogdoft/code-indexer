using CodeSemanticIndexer.Cli;
using Shouldly;

namespace CodeSemanticIndexer.Tests.Cli;

public class ProjectNameResolverTests
{
    [Fact]
    public void Should_UseProvidedName_When_NameIsGiven()
    {
        var result = ProjectNameResolver.Resolve("MyApp", "/tmp/anything/semantic-ir.jsonl");

        result.ShouldBe("MyApp");
    }

    [Fact]
    public void Should_TrimProvidedName_When_NameHasSurroundingWhitespace()
    {
        var result = ProjectNameResolver.Resolve("  MyApp  ", "/tmp/anything/semantic-ir.jsonl");

        result.ShouldBe("MyApp");
    }

    [Fact]
    public void Should_DetectGitRepositoryName_When_NameIsBlankAndInputFileIsInsideAGitRepository()
    {
        var root = CreateTempDirectory();
        try
        {
            var repoDir = Path.Combine(root, "my-repo");
            var nestedDir = Path.Combine(repoDir, "output", "nested");
            Directory.CreateDirectory(Path.Combine(repoDir, ".git"));
            Directory.CreateDirectory(nestedDir);
            var inputFile = Path.Combine(nestedDir, "semantic-ir.jsonl");
            File.WriteAllText(inputFile, string.Empty);

            var result = ProjectNameResolver.Resolve(null, inputFile);

            result.ShouldBe("my-repo");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Should_FallBackToFolderName_When_NameIsBlankAndNoGitRepositoryIsFound()
    {
        var root = CreateTempDirectory();
        try
        {
            var folder = Path.Combine(root, "just-a-folder");
            Directory.CreateDirectory(folder);
            var inputFile = Path.Combine(folder, "semantic-ir.jsonl");
            File.WriteAllText(inputFile, string.Empty);

            var result = ProjectNameResolver.Resolve("   ", inputFile);

            result.ShouldBe("just-a-folder");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static string CreateTempDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "cs-indexer-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }
}
