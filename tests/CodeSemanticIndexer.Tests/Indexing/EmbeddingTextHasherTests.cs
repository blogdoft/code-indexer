using CodeSemanticIndexer.Indexing;
using Shouldly;

namespace CodeSemanticIndexer.Tests.Indexing;

public class EmbeddingTextHasherTests
{
    [Fact]
    public void Should_ReturnSameHash_When_TextIsIdentical()
    {
        var a = EmbeddingTextHasher.Hash("Entity kind: method.");
        var b = EmbeddingTextHasher.Hash("Entity kind: method.");

        a.ShouldBe(b);
    }

    [Fact]
    public void Should_ReturnDifferentHash_When_TextDiffers()
    {
        var a = EmbeddingTextHasher.Hash("Entity kind: method.");
        var b = EmbeddingTextHasher.Hash("Entity kind: type.");

        a.ShouldNotBe(b);
    }

    [Fact]
    public void Should_ReturnLowercase64CharacterHexDigest_When_HashingAnyText()
    {
        var hash = EmbeddingTextHasher.Hash("anything");

        hash.Length.ShouldBe(64);
        hash.ShouldMatch("^[0-9a-f]{64}$");
    }

    [Fact]
    public void Should_ReturnKnownSha256Value_When_HashingEmptyString()
    {
        // SHA-256("") is a well-known constant, useful to catch encoding regressions.
        EmbeddingTextHasher.Hash(string.Empty)
            .ShouldBe("e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855");
    }
}
