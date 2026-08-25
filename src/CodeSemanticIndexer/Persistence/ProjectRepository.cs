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
        INSERT INTO projects (name)
        VALUES (@Name)
        ON CONFLICT (name) DO UPDATE SET name = EXCLUDED.name
        RETURNING id;
        """;

    private const string ListProjectsSql =
        """
        SELECT id, name, created_at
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

    public async Task<long> EnsureProjectAsync(string name, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        return await ExecuteAsync(() => connection.QuerySingleAsync<long>(
            new CommandDefinition(EnsureProjectSql, new { Name = name }, cancellationToken: cancellationToken)))
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ProjectRecord>> ListProjectsAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        // Queried as a tuple (mapped positionally by Dapper, not by column name/type) rather than
        // directly into ProjectRecord: Npgsql returns "timestamptz" as DateTime (Kind=Utc), which
        // does not match ProjectRecord's DateTimeOffset constructor parameter for Dapper's
        // reader-type-based record materialization.
        var rows = await ExecuteAsync(() => connection.QueryAsync<(long Id, string Name, DateTime CreatedAt)>(
            new CommandDefinition(ListProjectsSql, cancellationToken: cancellationToken)))
            .ConfigureAwait(false);

        return rows.Select(row => new ProjectRecord(row.Id, row.Name, new DateTimeOffset(row.CreatedAt, TimeSpan.Zero))).ToList();
    }

    private async Task<NpgsqlConnection> OpenConnectionAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await _dataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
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
            return await action().ConfigureAwait(false);
        }
        catch (NpgsqlException ex)
        {
            throw new DatabaseUnavailableException($"PostgreSQL operation failed: {ex.Message}", ex);
        }
    }
}
