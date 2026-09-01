using CodeSemanticIndexer.Cli;
using Shouldly;

namespace CodeSemanticIndexer.Tests.Cli;

public class GitHostUrlBuilderTests
{
    [Fact]
    public void Should_InferGitHub_When_HostIsGitHubDotCom()
    {
        GitHostUrlBuilder.InferFlavor("github.com").ShouldBe(GitHostFlavor.GitHub);
    }

    [Fact]
    public void Should_InferGitLab_When_HostIsGitLabDotCom()
    {
        GitHostUrlBuilder.InferFlavor("gitlab.com").ShouldBe(GitHostFlavor.GitLab);
    }

    [Fact]
    public void Should_ReturnNull_When_HostIsSelfHosted()
    {
        GitHostUrlBuilder.InferFlavor("git.mycompany.com").ShouldBeNull();
    }

    [Fact]
    public void Should_BuildGitHubStyleUrls()
    {
        var remote = new ParsedRemote("github.com", "acme", "my-app");

        var (gitUrl, gitRawUrl) = GitHostUrlBuilder.BuildUrls(remote, "main", GitHostFlavor.GitHub);

        gitUrl.ShouldBe("https://github.com/acme/my-app/blob/main");
        gitRawUrl.ShouldBe("https://raw.githubusercontent.com/acme/my-app/main");
    }

    [Fact]
    public void Should_BuildGitLabStyleUrls_When_OwnerPathHasNestedGroups()
    {
        var remote = new ParsedRemote("gitlab.com", "acme/platform", "my-app");

        var (gitUrl, gitRawUrl) = GitHostUrlBuilder.BuildUrls(remote, "main", GitHostFlavor.GitLab);

        gitUrl.ShouldBe("https://gitlab.com/acme/platform/my-app/-/blob/main");
        gitRawUrl.ShouldBe("https://gitlab.com/acme/platform/my-app/-/raw/main");
    }

    [Fact]
    public void Should_BuildForgejoOrGiteaStyleUrls()
    {
        var remote = new ParsedRemote("git.mycompany.com", "team", "app");

        var (gitUrl, gitRawUrl) = GitHostUrlBuilder.BuildUrls(remote, "main", GitHostFlavor.ForgejoOrGitea);

        gitUrl.ShouldBe("https://git.mycompany.com/team/app/src/branch/main");
        gitRawUrl.ShouldBe("https://git.mycompany.com/team/app/raw/branch/main");
    }
}
