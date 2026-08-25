namespace CodeSemanticIndexer.Persistence;

/// <summary>One row of the projects table: a codebase indexed by one or more runs of this CLI.</summary>
public sealed record ProjectRecord(long Id, string Name, DateTimeOffset CreatedAt);
