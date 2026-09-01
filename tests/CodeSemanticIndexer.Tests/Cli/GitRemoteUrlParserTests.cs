using CodeSemanticIndexer.Cli;
using Shouldly;

namespace CodeSemanticIndexer.Tests.Cli;

public class GitRemoteUrlParserTests
{
    [Fact]
    public void Should_ParseScpLikeShorthand()
    {
        var result = GitRemoteUrlParser.Parse("git@github.com:acme/my-app.git");

        result.ShouldBe(new ParsedRemote("github.com", "acme", "my-app"));
    }

    [Fact]
    public void Should_ParseSshUrl()
    {
        var result = GitRemoteUrlParser.Parse("ssh://git@github.com/acme/my-app.git");

        result.ShouldBe(new ParsedRemote("github.com", "acme", "my-app"));
    }

    [Fact]
    public void Should_ParseHttpsUrl_When_UrlHasGitSuffix()
    {
        var result = GitRemoteUrlParser.Parse("https://github.com/acme/my-app.git");

        result.ShouldBe(new ParsedRemote("github.com", "acme", "my-app"));
    }

    [Fact]
    public void Should_ParseHttpsUrl_When_UrlHasNoGitSuffix()
    {
        var result = GitRemoteUrlParser.Parse("https://gitlab.example.com/acme/my-app");

        result.ShouldBe(new ParsedRemote("gitlab.example.com", "acme", "my-app"));
    }

    [Fact]
    public void Should_KeepNestedGroupsInOwnerPath_When_UrlHasGitLabSubgroups()
    {
        var result = GitRemoteUrlParser.Parse("https://gitlab.com/acme/platform/my-app.git");

        result.ShouldBe(new ParsedRemote("gitlab.com", "acme/platform", "my-app"));
    }

    [Fact]
    public void Should_IgnorePort_When_SshUrlHasAnExplicitPort()
    {
        var result = GitRemoteUrlParser.Parse("ssh://git@forgejo.home.arpa:2222/sauron/code-indexer.git");

        result.ShouldBe(new ParsedRemote("forgejo.home.arpa", "sauron", "code-indexer"));
    }

    [Fact]
    public void Should_ReturnNull_When_UrlHasNoRepositoryPath()
    {
        var result = GitRemoteUrlParser.Parse("https://github.com/acme");

        result.ShouldBeNull();
    }

    [Fact]
    public void Should_ReturnNull_When_UrlIsNotRecognized()
    {
        var result = GitRemoteUrlParser.Parse("not a url");

        result.ShouldBeNull();
    }

    [Fact]
    public void Should_ReturnNull_When_UrlIsBlank()
    {
        var result = GitRemoteUrlParser.Parse("   ");

        result.ShouldBeNull();
    }
}
