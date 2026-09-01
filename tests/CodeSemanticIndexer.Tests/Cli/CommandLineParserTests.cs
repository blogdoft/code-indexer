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
        result.Options!.Command.ShouldBe(CliCommand.Index);
        result.Options.InputFile.ShouldBe("./semantic-ir.jsonl");
        result.Options.Verbose.ShouldBeFalse();
    }

    [Theory]
    [InlineData("--project")]
    [InlineData("-p")]
    public void Should_ParseProjectName_When_ProjectOptionGiven(string flag)
    {
        var result = CommandLineParser.Parse(["./semantic-ir.jsonl", flag, "MyApp"]);

        result.Options!.ProjectName.ShouldBe("MyApp");
    }

    [Fact]
    public void Should_ReturnError_When_ProjectOptionMissingValue()
    {
        var result = CommandLineParser.Parse(["./semantic-ir.jsonl", "--project"]);

        result.Error.ShouldNotBeNull();
    }

    [Fact]
    public void Should_ParseListProjectsCommand_When_FirstArgumentIsListProjects()
    {
        var result = CommandLineParser.Parse(["list-projects"]);

        result.Error.ShouldBeNull();
        result.Options.ShouldNotBeNull();
        result.Options!.Command.ShouldBe(CliCommand.ListProjects);
        result.Options.InputFile.ShouldBeNull();
    }

    [Fact]
    public void Should_ParseListProjectsCommand_When_CasingDiffers()
    {
        var result = CommandLineParser.Parse(["List-Projects"]);

        result.Options!.Command.ShouldBe(CliCommand.ListProjects);
    }

    [Fact]
    public void Should_ParseListProjectsWithVerbose_When_VerboseFlagGiven()
    {
        var result = CommandLineParser.Parse(["list-projects", "--verbose"]);

        result.Options!.Command.ShouldBe(CliCommand.ListProjects);
        result.Options.Verbose.ShouldBeTrue();
    }

    [Fact]
    public void Should_ReturnError_When_ListProjectsGivenAnUnknownOption()
    {
        var result = CommandLineParser.Parse(["list-projects", "--project", "MyApp"]);

        result.Error.ShouldNotBeNull();
    }

    [Fact]
    public void Should_ParseMigrateCommand_When_FirstArgumentIsMigrate()
    {
        var result = CommandLineParser.Parse(["migrate"]);

        result.Error.ShouldBeNull();
        result.Options.ShouldNotBeNull();
        result.Options!.Command.ShouldBe(CliCommand.Migrate);
        result.Options.InputFile.ShouldBeNull();
    }

    [Fact]
    public void Should_ParseMigrateCommand_When_CasingDiffers()
    {
        var result = CommandLineParser.Parse(["Migrate"]);

        result.Options!.Command.ShouldBe(CliCommand.Migrate);
    }

    [Fact]
    public void Should_ParseMigrateWithVerbose_When_VerboseFlagGiven()
    {
        var result = CommandLineParser.Parse(["migrate", "--verbose"]);

        result.Options!.Command.ShouldBe(CliCommand.Migrate);
        result.Options.Verbose.ShouldBeTrue();
    }

    [Fact]
    public void Should_ReturnError_When_MigrateGivenAnUnknownOption()
    {
        var result = CommandLineParser.Parse(["migrate", "--project", "MyApp"]);

        result.Error.ShouldNotBeNull();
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
