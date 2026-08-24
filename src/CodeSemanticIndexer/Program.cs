using CodeSemanticIndexer;
using CodeSemanticIndexer.Cli;
using CodeSemanticIndexer.Configuration;
using CodeSemanticIndexer.Embeddings;
using CodeSemanticIndexer.Indexing;
using CodeSemanticIndexer.Input;
using CodeSemanticIndexer.Migrations;
using CodeSemanticIndexer.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;

var parseResult = CommandLineParser.Parse(args);

if (parseResult.ShowHelp)
{
    Console.WriteLine(CommandLineParser.HelpText);
    return ExitCode.Success;
}

if (parseResult.Error is not null)
{
    Console.Error.WriteLine($"Error: {parseResult.Error}");
    Console.Error.WriteLine();
    Console.Error.WriteLine(CommandLineParser.HelpText);
    return ExitCode.InvalidCommandLine;
}

var cliOptions = parseResult.Options!;

using var cancellationSource = new CancellationTokenSource();
var cancelRequested = false;
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    if (cancelRequested)
    {
        return;
    }

    cancelRequested = true;
    Console.Error.WriteLine();
    Console.Error.WriteLine("Cancellation requested - finishing the in-flight batch, then stopping...");
    cancellationSource.Cancel();
};

var environmentName = cliOptions.EnvironmentName
    ?? Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT")
    ?? Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT");

var configuration = new ConfigurationBuilder()
    .SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json", optional: false, reloadOnChange: false)
    .AddJsonFile($"appsettings.{environmentName}.json", optional: true, reloadOnChange: false)
    .AddEnvironmentVariables()
    .Build();

using var loggerFactory = LoggerFactory.Create(builder =>
{
    builder
        .AddSimpleConsole(o =>
        {
            o.SingleLine = true;
            o.TimestampFormat = "HH:mm:ss ";
        })
        .SetMinimumLevel(cliOptions.Verbose ? LogLevel.Debug : LogLevel.Information);
});

var logger = loggerFactory.CreateLogger("CodeSemanticIndexer");

try
{
    if (!File.Exists(cliOptions.InputFile))
    {
        throw new InputFileNotFoundException(cliOptions.InputFile);
    }

    WarnOnUnexpectedExtension(cliOptions.InputFile, logger);

    var embeddingOptions = configuration.GetSection(EmbeddingOptions.SectionName).Get<EmbeddingOptions>() ?? new EmbeddingOptions();
    var indexingOptions = configuration.GetSection(IndexingOptions.SectionName).Get<IndexingOptions>() ?? new IndexingOptions();
    EmbeddingOptionsValidator.Validate(embeddingOptions);

    var connectionString = configuration.GetConnectionString("Database");
    if (string.IsNullOrWhiteSpace(connectionString))
    {
        throw new ConfigurationValidationException(
            "ConnectionStrings:Database is required (see appsettings.json / appsettings.Example.json).");
    }

    PrintRunHeader(cliOptions.InputFile, embeddingOptions, connectionString);

    using var httpClient = new HttpClient();
    var embeddingGenerator = EmbeddingGeneratorFactory.Create(embeddingOptions, loggerFactory, httpClient);
    try
    {
        var dataSourceBuilder = new NpgsqlDataSourceBuilder(connectionString);
        dataSourceBuilder.UseVector();
        await using var dataSource = dataSourceBuilder.Build();

        var migrationRunner = new SqlMigrationRunner(dataSource, loggerFactory.CreateLogger<SqlMigrationRunner>());
        var repository = new PostgresCodeDocumentRepository(dataSource, migrationRunner);
        var reader = new JsonlSemanticDocumentReader(loggerFactory.CreateLogger<JsonlSemanticDocumentReader>());

        var indexer = new SemanticIndexer(
            reader, embeddingGenerator, repository, embeddingOptions, indexingOptions, loggerFactory.CreateLogger<SemanticIndexer>());

        var result = await indexer.RunAsync(cliOptions.InputFile, cancellationSource.Token).ConfigureAwait(false);

        PrintSummary(result);

        return result.Failures > 0 ? ExitCode.UnhandledError : ExitCode.Success;
    }
    finally
    {
        if (embeddingGenerator is IDisposable disposable)
        {
            disposable.Dispose();
        }
    }
}
catch (OperationCanceledException) when (cancellationSource.IsCancellationRequested)
{
    Console.Error.WriteLine("Run cancelled.");
    return ExitCode.Cancelled;
}
catch (CodeSemanticIndexerException ex)
{
    logger.LogError("{Message}", ex.Message);
    return ex.ExitCode;
}
catch (Exception ex)
{
    logger.LogCritical(ex, "Unhandled error.");
    return ExitCode.UnhandledError;
}

static void WarnOnUnexpectedExtension(string path, ILogger logger)
{
    var extension = Path.GetExtension(path);
    string[] expected = [".jsonl", ".ndjson", ".json"];
    if (!expected.Contains(extension, StringComparer.OrdinalIgnoreCase))
    {
        logger.LogWarning(
            "Input file '{Path}' does not have one of the expected extensions ({Expected}); attempting to read it as JSON Lines anyway.",
            path, string.Join(", ", expected));
    }
}

static void PrintRunHeader(string inputFile, EmbeddingOptions embeddingOptions, string connectionString)
{
    Console.WriteLine("Input:");
    Console.WriteLine(Path.GetFullPath(inputFile));
    Console.WriteLine();
    Console.WriteLine("Embedding provider:");
    Console.WriteLine(embeddingOptions.Provider);
    Console.WriteLine();
    Console.WriteLine("Model:");
    Console.WriteLine(embeddingOptions.Model);
    Console.WriteLine();
    Console.WriteLine("Database:");
    Console.WriteLine(DescribeDatabase(connectionString));
    Console.WriteLine();
    Console.WriteLine("Reading documents...");
    Console.WriteLine();
}

static string DescribeDatabase(string connectionString)
{
    try
    {
        var builder = new NpgsqlConnectionStringBuilder(connectionString);
        return $"{builder.Database} (host: {builder.Host}:{builder.Port})";
    }
    catch (Exception)
    {
        return "<unparsable connection string>";
    }
}

static void PrintSummary(IndexingResult result)
{
    Console.WriteLine();
    Console.WriteLine($"Documents read:        {result.DocumentsRead,10:N0}");
    Console.WriteLine($"Documents skipped:      {result.DocumentsSkippedEmpty,10:N0}");
    Console.WriteLine($"Documents unchanged:    {result.DocumentsUnchanged,10:N0}");
    Console.WriteLine($"Embeddings generated:   {result.EmbeddingsGenerated,10:N0}");
    Console.WriteLine($"Documents indexed:      {result.DocumentsIndexed,10:N0}");
    Console.WriteLine($"Failures:               {result.Failures,10:N0}");
    Console.WriteLine();

    if (result.EmbeddingDimensions is { } dimensions)
    {
        Console.WriteLine("Embedding dimensions:");
        Console.WriteLine(dimensions);
        Console.WriteLine();
    }

    Console.WriteLine("Elapsed:");
    Console.WriteLine(result.Elapsed);
}
