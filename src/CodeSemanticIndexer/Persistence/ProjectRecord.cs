namespace CodeSemanticIndexer.Persistence;

/// <summary>One row of the projects table: a codebase indexed by one or more runs of this CLI.</summary>
/// <param name="gitUrl">
/// Optional web UI base URL (e.g. a GitHub/Forgejo "blob" URL for a branch) meant to be concatenated
/// with a <see cref="CodeDocumentRecord"/>'s source file path to link straight to the source.
/// </param>
/// <param name="gitRawUrl">Optional raw-content base URL (e.g. raw.githubusercontent.com for a branch), used the same way as <paramref name="gitUrl"/>.</param>
public sealed record ProjectRecord(long id, string name, DateTimeOffset createdAt, string? gitUrl, string? gitRawUrl);
