using CodeSemanticIndexer.Cli;
using Shouldly;

namespace CodeSemanticIndexer.Tests.Cli;

public class GitRepositoryDetectorTests
{
    [Fact]
    public void Should_ReadRemoteUrlAndBranch_When_RepositoryHasOriginAndIsOnABranch()
    {
        var root = CreateTempDirectory();
        try
        {
            var repoDir = Path.Combine(root, "my-repo");
            CreateGitDirectory(
                repoDir,
                config: """
                [remote "origin"]
                    url = git@github.com:acme/my-app.git
                    fetch = +refs/heads/*:refs/remotes/origin/*
                """,
                head: "ref: refs/heads/main\n");
            var inputFile = WriteInputFile(repoDir);

            var result = GitRepositoryDetector.Detect(inputFile);

            result.ShouldNotBeNull();
            result.remoteUrl.ShouldBe("git@github.com:acme/my-app.git");
            result.branch.ShouldBe("main");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Should_WalkUpToFindRepositoryRoot_When_InputFileIsNested()
    {
        var root = CreateTempDirectory();
        try
        {
            var repoDir = Path.Combine(root, "my-repo");
            CreateGitDirectory(repoDir, config: """
                [remote "origin"]
                    url = https://gitlab.com/acme/my-app.git
                """, head: "ref: refs/heads/develop\n");
            var nestedDir = Path.Combine(repoDir, "output", "nested");
            Directory.CreateDirectory(nestedDir);
            var inputFile = Path.Combine(nestedDir, "semantic-ir.jsonl");
            File.WriteAllText(inputFile, string.Empty);

            var result = GitRepositoryDetector.Detect(inputFile);

            result.ShouldNotBeNull();
            result.repositoryRoot.ShouldBe(repoDir);
            result.remoteUrl.ShouldBe("https://gitlab.com/acme/my-app.git");
            result.branch.ShouldBe("develop");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Should_ReturnNullBranch_When_HeadIsDetached()
    {
        var root = CreateTempDirectory();
        try
        {
            var repoDir = Path.Combine(root, "my-repo");
            CreateGitDirectory(
                repoDir,
                config: """
                [remote "origin"]
                    url = git@github.com:acme/my-app.git
                """,
                head: "a1b2c3d4e5f60718293a4b5c6d7e8f9012345678\n");
            var inputFile = WriteInputFile(repoDir);

            var result = GitRepositoryDetector.Detect(inputFile);

            result.ShouldNotBeNull();
            result.remoteUrl.ShouldBe("git@github.com:acme/my-app.git");
            result.branch.ShouldBeNull();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Should_ReturnNullRemoteUrl_When_RepositoryHasNoOriginRemote()
    {
        var root = CreateTempDirectory();
        try
        {
            var repoDir = Path.Combine(root, "my-repo");
            CreateGitDirectory(repoDir, config: string.Empty, head: "ref: refs/heads/main\n");
            var inputFile = WriteInputFile(repoDir);

            var result = GitRepositoryDetector.Detect(inputFile);

            result.ShouldNotBeNull();
            result.remoteUrl.ShouldBeNull();
            result.branch.ShouldBe("main");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Should_ReturnNullRemoteAndBranch_When_GitEntryIsAFile()
    {
        var root = CreateTempDirectory();
        try
        {
            var repoDir = Path.Combine(root, "my-repo");
            Directory.CreateDirectory(repoDir);
            File.WriteAllText(Path.Combine(repoDir, ".git"), "gitdir: ../.git/worktrees/my-repo\n");
            var inputFile = WriteInputFile(repoDir);

            var result = GitRepositoryDetector.Detect(inputFile);

            result.ShouldNotBeNull();
            result.remoteUrl.ShouldBeNull();
            result.branch.ShouldBeNull();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Should_ReturnNull_When_NoGitRepositoryIsFound()
    {
        var root = CreateTempDirectory();
        try
        {
            var folder = Path.Combine(root, "just-a-folder");
            Directory.CreateDirectory(folder);
            var inputFile = Path.Combine(folder, "semantic-ir.jsonl");
            File.WriteAllText(inputFile, string.Empty);

            var result = GitRepositoryDetector.Detect(inputFile);

            result.ShouldBeNull();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static void CreateGitDirectory(string repoDir, string config, string head)
    {
        var gitDir = Path.Combine(repoDir, ".git");
        Directory.CreateDirectory(gitDir);
        File.WriteAllText(Path.Combine(gitDir, "config"), config);
        File.WriteAllText(Path.Combine(gitDir, "HEAD"), head);
    }

    private static string WriteInputFile(string repoDir)
    {
        var inputFile = Path.Combine(repoDir, "semantic-ir.jsonl");
        File.WriteAllText(inputFile, string.Empty);
        return inputFile;
    }

    private static string CreateTempDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "cs-indexer-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }
}
