using System.Security.Cryptography;
using System.Text;

namespace CodeSemanticIndexer.Indexing;

/// <summary>Computes the deterministic hash used for change detection (see README "Change detection").</summary>
public static class EmbeddingTextHasher
{
    /// <summary>SHA-256 hex digest (lowercase, 64 chars) of the UTF-8 bytes of <paramref name="embeddingText"/>.</summary>
    public static string Hash(string embeddingText)
    {
        var bytes = Encoding.UTF8.GetBytes(embeddingText);
        var hash = SHA256.HashData(bytes);
        return Convert.ToHexStringLower(hash);
    }
}
