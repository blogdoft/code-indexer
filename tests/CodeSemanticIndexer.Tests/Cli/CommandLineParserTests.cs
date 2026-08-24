using CodeSemanticIndexer.Cli;
using Shouldly;

namespace CodeSemanticIndexer.Tests.Cli;

public class CommandLineParserTests
{
    [Fact]
    public void Should_ParseInputFile_When_OnlyPositionalArgumentGiven()
    {
        var result = CommandLineParser.Parse(["./semantic-ir.jsonl"]);

        result.Error.ShouldBeNull();
        result.ShowHelp.ShouldBeFalse();
        result.Options.ShouldNotBeNull();
        result.Options!.InputFile.ShouldBe("./semantic-ir.jsonl");
        result.Options.Verbose.ShouldBeFalse();
    }

    [Theory]
    [InlineData("--verbose")]
    [InlineData("-v")]
    public void Should_SetVerbose_When_VerboseFlagGiven(string flag)
    {
        var result = CommandLineParser.Parse(["./semantic-ir.jsonl", flag]);

        result.Options!.Verbose.ShouldBeTrue();
    }

    [Theory]
    [InlineData("--help")]
    [InlineData("-h")]
    public void Should_ShowHelp_When_HelpFlagGiven(string flag)
    {
        var result = CommandLineParser.Parse([flag]);

        result.ShowHelp.ShouldBeTrue();
    }

    [Fact]
    public void Should_ReturnError_When_InputFileMissing()
    {
        var result = CommandLineParser.Parse([]);

        result.Error.ShouldNotBeNull();
        result.Options.ShouldBeNull();
    }

    [Fact]
    public void Should_ReturnError_When_UnknownOptionGiven()
    {
        var result = CommandLineParser.Parse(["./file.jsonl", "--bogus"]);

        result.Error.ShouldNotBeNull();
    }

    [Fact]
    public void Should_ReturnError_When_TwoPositionalArgumentsGiven()
    {
        var result = CommandLineParser.Parse(["./a.jsonl", "./b.jsonl"]);

        result.Error.ShouldNotBeNull();
    }

    [Fact]
    public void Should_ParseEnvironmentName_When_EnvironmentOptionGiven()
    {
        var result = CommandLineParser.Parse(["./file.jsonl", "--environment", "Production"]);

        result.Options!.EnvironmentName.ShouldBe("Production");
    }
}
