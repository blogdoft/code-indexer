using CodeSemanticIndexer;
using CodeSemanticIndexer.Configuration;
using CodeSemanticIndexer.Embeddings.Local;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;

namespace CodeSemanticIndexer.Tests.Embeddings.Local;

public class LocalEmbeddingGeneratorTests
{
    [Fact]
    public void Should_Throw_When_LocalModelPathIsMissing()
    {
        var options = new EmbeddingOptions { Provider = "Local", Model = "bge-small", LocalModelPath = null };

        Should.Throw<ConfigurationValidationException>(
            () => new LocalEmbeddingGenerator(options, NullLogger<LocalEmbeddingGenerator>.Instance));
    }

    [Fact]
    public void Should_Throw_When_ModelDirectoryDoesNotExist()
    {
        var options = new EmbeddingOptions { Provider = "Local", Model = "bge-small", LocalModelPath = "/no/such/directory" };

        Should.Throw<ConfigurationValidationException>(
            () => new LocalEmbeddingGenerator(options, NullLogger<LocalEmbeddingGenerator>.Instance));
    }

    [Fact]
    public void Should_ThrowWithGuidanceAboutSentencePieceModels_When_VocabFileIsMissing()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"csi-local-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllBytes(Path.Combine(directory, "model.onnx"), [0x00]);
            var options = new EmbeddingOptions { Provider = "Local", Model = "bge-m3", LocalModelPath = directory };

            var ex = Should.Throw<ConfigurationValidationException>(
                () => new LocalEmbeddingGenerator(options, NullLogger<LocalEmbeddingGenerator>.Instance));

            ex.Message.ShouldContain("vocab.txt");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
