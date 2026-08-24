using Microsoft.Extensions.Logging;
using Npgsql;

namespace CodeSemanticIndexer.Migrations;

/// <summary>
/// Applies versioned, plain-SQL migrations from Migrations/Sql (copied next to the built
/// executable) in filename order, tracking what has already run in a "schema_migrations" table.
/// Deliberately not hidden inside the repository: schema changes are explicit files anyone can
/// read, in source control, independent of the persistence code that queries the tables.
/// </summary>
public sealed class SqlMigrationRunner
{
    private readonly NpgsqlDataSource _dataSource;
    private readonly ILogger<SqlMigrationRunner> _logger;
    private readonly string _migrationsDirectory;

    public SqlMigrationRunner(NpgsqlDataSource dataSource, ILogger<SqlMigrationRunner> logger, string? migrationsDirectory = null)
    {
        _dataSource = dataSource;
        _logger = logger;
        _migrationsDirectory = migrationsDirectory ?? Path.Combine(AppContext.BaseDirectory, "Migrations", "Sql");
    }

    public async Task RunAsync(CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(_migrationsDirectory))
        {
            throw new DatabaseUnavailableException(
                $"Migrations directory not found: '{_migrationsDirectory}'.",
                new DirectoryNotFoundException(_migrationsDirectory));
        }

        await using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        await using (var createTracking = connection.CreateCommand())
        {
            createTracking.CommandText =
                """
                CREATE TABLE IF NOT EXISTS schema_migrations
                (
                    version    text PRIMARY KEY,
                    applied_at timestamptz NOT NULL DEFAULT now()
                );
                """;
            await createTracking.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        var appliedVersions = new HashSet<string>();
        await using (var readApplied = connection.CreateCommand())
        {
            readApplied.CommandText = "SELECT version FROM schema_migrations;";
            await using var reader = await readApplied.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                appliedVersions.Add(reader.GetString(0));
            }
        }

        var migrationFiles = Directory
            .GetFiles(_migrationsDirectory, "*.sql")
            .OrderBy(path => Path.GetFileName(path), StringComparer.Ordinal)
            .ToList();

        foreach (var file in migrationFiles)
        {
            var version = Path.GetFileName(file);
            if (appliedVersions.Contains(version))
            {
                continue;
            }

            _logger.LogInformation("Applying database migration {Version}...", version);
            var sql = await File.ReadAllTextAsync(file, cancellationToken).ConfigureAwait(false);

            await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await using (var apply = connection.CreateCommand())
                {
                    apply.Transaction = transaction;
                    apply.CommandText = sql;
                    await apply.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                }

                await using (var recordVersion = connection.CreateCommand())
                {
                    recordVersion.Transaction = transaction;
                    recordVersion.CommandText = "INSERT INTO schema_migrations (version) VALUES ($1);";
                    recordVersion.Parameters.AddWithValue(version);
                    await recordVersion.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                }

                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                throw;
            }
        }
    }

    private async Task<NpgsqlConnection> OpenConnectionAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await _dataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is NpgsqlException or System.Net.Sockets.SocketException)
        {
            throw new DatabaseUnavailableException($"Could not connect to PostgreSQL: {ex.Message}", ex);
        }
    }
}
