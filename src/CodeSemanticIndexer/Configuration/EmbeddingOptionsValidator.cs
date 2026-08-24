namespace CodeSemanticIndexer.Configuration;

/// <summary>
/// Validates configuration at startup so failures surface as a clear <see cref="ConfigurationValidationException"/>
/// before any file is read or any network/database call is made.
/// </summary>
public static class EmbeddingOptionsValidator
{
    public static readonly IReadOnlyCollection<string> KnownProviders = ["OpenAI", "OpenAICompatible", "Local"];

    public static void Validate(EmbeddingOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.Provider))
        {
            throw new ConfigurationValidationException(
                $"Embeddings:Provider is required. Known providers: {string.Join(", ", KnownProviders)}.");
        }

        if (!KnownProviders.Contains(options.Provider, StringComparer.OrdinalIgnoreCase))
        {
            throw new ConfigurationValidationException(
                $"Unknown Embeddings:Provider '{options.Provider}'. Known providers: {string.Join(", ", KnownProviders)}.");
        }

        if (string.IsNullOrWhiteSpace(options.Model))
        {
            throw new ConfigurationValidationException("Embeddings:Model is required.");
        }

        if (options.BatchSize <= 0)
        {
            throw new ConfigurationValidationException("Embeddings:BatchSize must be greater than zero.");
        }

        if (options.TimeoutSeconds <= 0)
        {
            throw new ConfigurationValidationException("Embeddings:TimeoutSeconds must be greater than zero.");
        }

        if (options.MaxRetries < 0)
        {
            throw new ConfigurationValidationException("Embeddings:MaxRetries cannot be negative.");
        }

        if (options.Dimensions is <= 0)
        {
            throw new ConfigurationValidationException("Embeddings:Dimensions must be greater than zero when specified.");
        }

        if (options.Provider.Equals("OpenAICompatible", StringComparison.OrdinalIgnoreCase)
            && string.IsNullOrWhiteSpace(options.BaseUrl))
        {
            throw new ConfigurationValidationException(
                "Embeddings:BaseUrl is required when Embeddings:Provider is 'OpenAICompatible'.");
        }

        if (options.Provider.Equals("Local", StringComparison.OrdinalIgnoreCase)
            && string.IsNullOrWhiteSpace(options.LocalModelPath))
        {
            throw new ConfigurationValidationException(
                "Embeddings:LocalModelPath is required when Embeddings:Provider is 'Local'.");
        }

        if (options.Provider.Equals("OpenAI", StringComparison.OrdinalIgnoreCase))
        {
            var apiKey = ResolveOpenAiApiKey(options);
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                throw new ConfigurationValidationException(
                    "No OpenAI API key found. Set Embeddings:ApiKey in configuration or the OPENAI_API_KEY environment variable.");
            }
        }
    }

    /// <summary>
    /// Resolves the OpenAI API key, preferring an explicit configuration value over the
    /// conventional OPENAI_API_KEY environment variable.
    /// </summary>
    public static string? ResolveOpenAiApiKey(EmbeddingOptions options) =>
        !string.IsNullOrWhiteSpace(options.ApiKey)
            ? options.ApiKey
            : Environment.GetEnvironmentVariable("OPENAI_API_KEY");
}
