using CodeSemanticIndexer;
using CodeSemanticIndexer.Input;
using CodeSemanticIndexer.Tests.TestData;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;

namespace CodeSemanticIndexer.Tests.Input;

public class JsonlSemanticDocumentReaderTests
{
    private readonly JsonlSemanticDocumentReader _reader = new(NullLogger<JsonlSemanticDocumentReader>.Instance);

    private async Task<List<SemanticDocumentReadResult>> ReadAllAsync(string content)
    {
        using var file = new TempFile(content);
        var results = new List<SemanticDocumentReadResult>();
        await foreach (var result in _reader.ReadAsync(file.Path))
        {
            results.Add(result);
        }

        return results;
    }

    [Fact]
    public async Task Should_ParseTypeDocument_When_KindIsType()
    {
        var results = await ReadAllAsync(SampleDocuments.TypeDocument);

        results.ShouldHaveSingleItem();
        var success = results[0].ShouldBeOfType<SemanticDocumentReadSuccess>();
        success.Document.Kind.ShouldBe("type");
        success.Document.Id.ShouldBe("T:MyApp.Services.OrderService");
        success.Document.Project.ShouldBe("MyApp.Services");
        success.Document.TypeName.ShouldBe("MyApp.Services.OrderService");
        success.Document.Member.ShouldBeNull();
        success.Document.EmbeddingText.ShouldContain("Entity kind: type.");
    }

    [Fact]
    public async Task Should_ParseMethodDocument_When_KindIsMethod()
    {
        var results = await ReadAllAsync(SampleDocuments.MethodDocument);

        results.ShouldHaveSingleItem();
        var success = results[0].ShouldBeOfType<SemanticDocumentReadSuccess>();
        success.Document.Kind.ShouldBe("method");
        success.Document.TypeName.ShouldBe("MyApp.Services.OrderService");
        success.Document.Member.ShouldBe("CreateAsync");
        success.Document.SourceFile.ShouldBe("src/OrderService.cs");
    }

    [Fact]
    public async Task Should_ReturnEmptyResult_When_FileIsEmpty()
    {
        var results = await ReadAllAsync(string.Empty);

        results.ShouldBeEmpty();
    }

    [Fact]
    public async Task Should_ReturnEmptyResult_When_FileContainsOnlyBlankLines()
    {
        var results = await ReadAllAsync("\n\n   \n\t\n");

        results.ShouldBeEmpty();
    }

    [Fact]
    public async Task Should_ReturnError_When_LineIsInvalidJson()
    {
        var results = await ReadAllAsync("not json at all");

        results.ShouldHaveSingleItem();
        var error = results[0].ShouldBeOfType<SemanticDocumentReadError>();
        error.LineNumber.ShouldBe(1);
        error.Message.ShouldContain("Invalid JSON");
    }

    [Theory]
    [InlineData("""{"kind":"type","project":"P","embeddingText":"x"}""", "id")]
    [InlineData("""{"id":"T:X","project":"P","embeddingText":"x"}""", "kind")]
    [InlineData("""{"id":"T:X","kind":"type","embeddingText":"x"}""", "project")]
    public async Task Should_ReturnError_When_RequiredFieldIsMissing(string line, string missingField)
    {
        var results = await ReadAllAsync(line);

        results.ShouldHaveSingleItem();
        var error = results[0].ShouldBeOfType<SemanticDocumentReadError>();
        error.Message.ShouldContain(missingField);
    }

    [Fact]
    public async Task Should_TreatMissingEmbeddingTextAsEmptyString_When_FieldIsAbsent()
    {
        var results = await ReadAllAsync(SampleDocuments.MethodDocumentMissingEmbeddingText);

        var success = results[0].ShouldBeOfType<SemanticDocumentReadSuccess>();
        success.Document.EmbeddingText.ShouldBe(string.Empty);
    }

    [Fact]
    public async Task Should_PreserveEmptyEmbeddingText_When_FieldIsPresentButEmpty()
    {
        var results = await ReadAllAsync(SampleDocuments.MethodDocumentEmptyEmbeddingText);

        var success = results[0].ShouldBeOfType<SemanticDocumentReadSuccess>();
        success.Document.EmbeddingText.ShouldBe(string.Empty);
    }

    [Fact]
    public async Task Should_ContinueReadingSubsequentLines_When_OneLineIsInvalid()
    {
        var content = string.Join('\n', [SampleDocuments.TypeDocument, "not json", SampleDocuments.MethodDocument]);

        var results = await ReadAllAsync(content);

        results.Count.ShouldBe(3);
        results[0].ShouldBeOfType<SemanticDocumentReadSuccess>();
        results[1].ShouldBeOfType<SemanticDocumentReadError>().LineNumber.ShouldBe(2);
        results[2].ShouldBeOfType<SemanticDocumentReadSuccess>();
    }

    [Fact]
    public async Task Should_PreserveRawDocumentAsMetadataSource_When_ParsingSucceeds()
    {
        var results = await ReadAllAsync(SampleDocuments.TypeDocument);

        var success = results[0].ShouldBeOfType<SemanticDocumentReadSuccess>();
        success.Document.RawDocument.GetProperty("typeKind").GetString().ShouldBe("class");
    }

    [Fact]
    public async Task Should_ResolveTypeNameFromTypeField_When_KindIsUnknown()
    {
        var content = """{"id":"X:Y","kind":"future-kind","project":"P","type":"Some.Type","embeddingText":"x"}""";

        var results = await ReadAllAsync(content);

        var success = results[0].ShouldBeOfType<SemanticDocumentReadSuccess>();
        success.Document.TypeName.ShouldBe("Some.Type");
    }

    [Fact]
    public void Should_ThrowInputFileNotFoundException_When_FileDoesNotExist()
    {
        var act = async () =>
        {
            await foreach (var _ in _reader.ReadAsync("/no/such/file.jsonl"))
            {
            }
        };

        Should.ThrowAsync<InputFileNotFoundException>(act);
    }
}
