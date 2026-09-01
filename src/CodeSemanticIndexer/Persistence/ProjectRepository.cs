using CodeSemanticIndexer.Migrations;
using Dapper;
using Npgsql;

namespace CodeSemanticIndexer.Persistence;

/// <summary>
/// PostgreSQL implementation of <see cref="IProjectRepository"/>, using Dapper for all SQL.
/// </summary>
public sealed class ProjectRepository : IProjectRepository
{
    private const string EnsureProjectSql =
        """
        INSERT INTO projects (name, git_url, git_raw_url)
        VALUES (@Name, @GitUrl, @GitRawUrl)
        ON CONFLICT (name) DO UPDATE SET
            git_url = COALESCE(EXCLUDED.git_url, projects.git_url),
            git_raw_url = COALESCE(EXCLUDED.git_raw_url, projects.git_raw_url)
        RETURNING id;
        """;

    private const string ListProjectsSql =
        """
        SELECT id, name, created_at, git_url, git_raw_url
        FROM projects
        ORDER BY name;
        """;

    private readonly NpgsqlDataSource _dataSource;
    private readonly DatabaseMigrator _migrator;

    public ProjectRepository(NpgsqlDataSource dataSource, DatabaseMigrator migrator)
    {
        _dataSource = dataSource;
        _migrator = migrator;
    }

    public Task EnsureSchemaAsync(CancellationToken cancellationToken = default)
    {
        _migrator.Apply();
        return Task.CompletedTask;
    }

    public async Task<long> EnsureProjectAsync(string name, string? gitUrl = null, string? gitRawUrl = null, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);

        return await ExecuteAsync(() => connection.QuerySingleAsync<long>(
            new CommandDefinition(EnsureProjectSql, new { Name = name, GitUrl = gitUrl, GitRawUrl = gitRawUrl }, cancellationToken: cancellationToken)))
            ;
    }

    public async Task<IReadOnlyList<ProjectRecord>> ListProjectsAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);

        // Queried as a tuple (mapped positionally by Dapper, not by column name/type) rather than
        // directly into ProjectRecord: Npgsql returns "timestamptz" as DateTime (Kind=Utc), which
        // does not match ProjectRecord's DateTimeOffset constructor parameter for Dapper's
        // reader-type-based record materialization.
        var rows = await ExecuteAsync(() => connection.QueryAsync<(long Id, string Name, DateTime CreatedAt, string? GitUrl, string? GitRawUrl)>(
            new CommandDefinition(ListProjectsSql, cancellationToken: cancellationToken)))
            ;

        return rows.Select(row => new ProjectRecord(row.Id, row.Name, new DateTimeOffset(row.CreatedAt, TimeSpan.Zero), row.GitUrl, row.GitRawUrl)).ToList();
    }

    private async Task<NpgsqlConnection> OpenConnectionAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await _dataSource.OpenConnectionAsync(cancellationToken);
        }
        catch (NpgsqlException ex)
        {
            throw new DatabaseUnavailableException($"Could not connect to PostgreSQL: {ex.Message}", ex);
        }
    }

    private static async Task<T> ExecuteAsync<T>(Func<Task<T>> action)
    {
        try
        {
            return await action();
        }
        catch (NpgsqlException ex)
        {
            throw new DatabaseUnavailableException($"PostgreSQL operation failed: {ex.Message}", ex);
        }
    }
}
