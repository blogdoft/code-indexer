namespace CodeSemanticIndexer.Persistence;

/// <summary>
/// Persists and looks up projects - the codebases indexed by this CLI. Every
/// <see cref="CodeDocumentRecord"/> belongs to exactly one project, resolved once per indexing run.
/// </summary>
public interface IProjectRepository
{
    /// <summary>Applies any pending schema migrations. Safe to call on every run.</summary>
    Task EnsureSchemaAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Idempotently registers (or fetches) the project with the given name, returning its
    /// database-generated numeric id.
    /// </summary>
    Task<long> EnsureProjectAsync(string name, CancellationToken cancellationToken = default);

    /// <summary>Lists every project currently stored, ordered by name.</summary>
    Task<IReadOnlyList<ProjectRecord>> ListProjectsAsync(CancellationToken cancellationToken = default);
}
