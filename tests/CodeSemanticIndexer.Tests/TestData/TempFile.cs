namespace CodeSemanticIndexer.Tests.TestData;

/// <summary>Writes content to a temp file and deletes it on Dispose - used by reader/integration tests.</summary>
public sealed class TempFile : IDisposable
{
    public TempFile(string content)
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"csi-test-{Guid.NewGuid():N}.jsonl");
        File.WriteAllText(Path, content);
    }

    public string Path { get; }

    public void Dispose()
    {
        if (File.Exists(Path))
        {
            File.Delete(Path);
        }
    }
}
