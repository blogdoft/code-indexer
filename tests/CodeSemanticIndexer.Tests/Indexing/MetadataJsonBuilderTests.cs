using System.Text.Json;
using CodeSemanticIndexer.Indexing;
using Shouldly;

namespace CodeSemanticIndexer.Tests.Indexing;

public class MetadataJsonBuilderTests
{
    private const string Document =
        """{"id":"T:X","kind":"type","project":"P","namespace":"NS","embeddingText":"the text to embed","calls":[{"target":"M:Y"}],"documentation":"summary"}""";

    [Fact]
    public void Should_RemoveEmbeddingText_When_StripIsTrue()
    {
        using var parsed = JsonDocument.Parse(Document);

        var json = MetadataJsonBuilder.Build(parsed.RootElement, stripEmbeddingText: true);

        using var result = JsonDocument.Parse(json);
        result.RootElement.TryGetProperty("embeddingText", out _).ShouldBeFalse();
    }

    [Fact]
    public void Should_KeepEmbeddingText_When_StripIsFalse()
    {
        using var parsed = JsonDocument.Parse(Document);

        var json = MetadataJsonBuilder.Build(parsed.RootElement, stripEmbeddingText: false);

        using var result = JsonDocument.Parse(json);
        result.RootElement.GetProperty("embeddingText").GetString().ShouldBe("the text to embed");
    }

    [Fact]
    public void Should_PreserveAllOtherFields_When_StrippingEmbeddingText()
    {
        using var parsed = JsonDocument.Parse(Document);

        var json = MetadataJsonBuilder.Build(parsed.RootElement, stripEmbeddingText: true);

        using var result = JsonDocument.Parse(json);
        result.RootElement.GetProperty("id").GetString().ShouldBe("T:X");
        result.RootElement.GetProperty("namespace").GetString().ShouldBe("NS");
        result.RootElement.GetProperty("documentation").GetString().ShouldBe("summary");
        result.RootElement.GetProperty("calls")[0].GetProperty("target").GetString().ShouldBe("M:Y");
    }
}
