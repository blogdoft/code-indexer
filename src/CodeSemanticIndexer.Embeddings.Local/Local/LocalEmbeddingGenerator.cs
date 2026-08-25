using CodeSemanticIndexer.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Microsoft.ML.Tokenizers;

namespace CodeSemanticIndexer.Embeddings.Local;

/// <summary>
/// In-process embedding provider running a locally supplied ONNX model, entirely offline.
///
/// Supported model family: single-vector, dense-output BERT-family sentence/text encoders
/// exported to ONNX with the standard "input_ids"/"attention_mask"(/"token_type_ids") inputs and
/// a token-level "last_hidden_state" output (e.g. sentence-transformers/all-MiniLM-L6-v2,
/// BAAI/bge-small-en-v1.5, BAAI/bge-base-en-v1.5, intfloat/e5-*), using a WordPiece
/// ("vocab.txt") tokenizer via <see cref="BertTokenizer"/>. Mean pooling over the attention mask
/// followed by optional L2 normalization is applied to derive the final sentence vector.
///
/// NOT supported: BAAI/bge-m3 cannot be run correctly by this provider. BGE-M3 uses an
/// XLM-RoBERTa backbone with a SentencePiece tokenizer (not WordPiece) and produces dense,
/// sparse and multi-vector (ColBERT-style) outputs simultaneously; Microsoft.ML.Tokenizers'
/// BertTokenizer cannot tokenize its vocabulary, and naively pooling its ONNX export's last
/// hidden state would silently produce a vector that does not match what the official BGE-M3
/// pipeline returns. Rather than fake support, this provider throws a clear configuration error
/// for such models. To use BGE-M3 locally, run it behind an OpenAI-compatible embeddings server
/// (e.g. Text Embeddings Inference, Infinity) and use the OpenAICompatible provider instead - see
/// the README "Local model" section.
/// </summary>
public sealed class LocalEmbeddingGenerator : IEmbeddingGenerator, IDisposable
{
    private const int MaxSequenceLength = 512;
    private const string ModelFileName = "model.onnx";
    private const string VocabFileName = "vocab.txt";

    private readonly InferenceSession _session;
    private readonly BertTokenizer _tokenizer;
    private readonly IReadOnlyCollection<string> _sessionInputNames;
    private readonly string _outputName;
    private readonly int? _expectedDimensions;
    private readonly bool _normalize;
    private readonly ILogger<LocalEmbeddingGenerator> _logger;
    private int? _observedDimensions;

    public LocalEmbeddingGenerator(EmbeddingOptions options, ILogger<LocalEmbeddingGenerator> logger)
    {
        _logger = logger;

        if (string.IsNullOrWhiteSpace(options.LocalModelPath))
        {
            throw new ConfigurationValidationException("Embeddings:LocalModelPath is required when Embeddings:Provider is 'Local'.");
        }

        var modelPath = Path.Combine(options.LocalModelPath, ModelFileName);
        var vocabPath = Path.Combine(options.LocalModelPath, VocabFileName);

        if (!File.Exists(modelPath))
        {
            throw new ConfigurationValidationException(
                $"Local embedding model not found at '{modelPath}'. Expected a BERT-family ONNX export named '{ModelFileName}' - see README 'Running the Local provider'.");
        }

        if (!File.Exists(vocabPath))
        {
            throw new ConfigurationValidationException(
                $"Local tokenizer vocabulary not found at '{vocabPath}'. Expected a WordPiece '{VocabFileName}'. " +
                "SentencePiece/BPE-tokenized models (including BAAI/bge-m3) are not supported by this provider - see README 'Running the Local provider'.");
        }

        _tokenizer = BertTokenizer.Create(vocabPath);

        try
        {
            _session = new InferenceSession(modelPath);
        }
        catch (Exception ex)
        {
            throw new ConfigurationValidationException($"Failed to load ONNX model '{modelPath}': {ex.Message}");
        }

        _sessionInputNames = _session.InputMetadata.Keys.ToArray();
        if (!_sessionInputNames.Contains("input_ids") || !_sessionInputNames.Contains("attention_mask"))
        {
            throw new ConfigurationValidationException(
                $"ONNX model '{modelPath}' does not expose the expected 'input_ids'/'attention_mask' inputs " +
                $"(found: {string.Join(", ", _sessionInputNames)}). Only BERT-family single-vector encoders are supported by the Local provider.");
        }

        _outputName = _session.OutputMetadata.ContainsKey("last_hidden_state")
            ? "last_hidden_state"
            : _session.OutputNames[0];

        Model = options.Model;
        _expectedDimensions = options.Dimensions;
        _normalize = options.Normalize;
    }

    public string Provider => "Local";

    public string Model { get; }

    public Task<IReadOnlyList<EmbeddingResult>> GenerateAsync(
        IReadOnlyList<string> texts,
        CancellationToken cancellationToken = default)
    {
        if (texts.Count == 0)
        {
            return Task.FromResult<IReadOnlyList<EmbeddingResult>>([]);
        }

        cancellationToken.ThrowIfCancellationRequested();

        var encoded = texts
            .Select(text => _tokenizer.EncodeToIds(text, MaxSequenceLength, addSpecialTokens: true, out _, out _))
            .ToList();

        var batchSize = texts.Count;
        var sequenceLength = Math.Max(1, encoded.Max(ids => ids.Count));

        var inputIds = new DenseTensor<long>([batchSize, sequenceLength]);
        var attentionMask = new DenseTensor<long>([batchSize, sequenceLength]);
        var tokenTypeIds = new DenseTensor<long>([batchSize, sequenceLength]);

        for (var b = 0; b < batchSize; b++)
        {
            var ids = encoded[b];
            for (var s = 0; s < sequenceLength; s++)
            {
                if (s < ids.Count)
                {
                    inputIds[b, s] = ids[s];
                    attentionMask[b, s] = 1;
                }
                else
                {
                    inputIds[b, s] = _tokenizer.PaddingTokenId;
                    attentionMask[b, s] = 0;
                }

                tokenTypeIds[b, s] = 0;
            }
        }

        var inputs = new List<NamedOnnxValue>
        {
            NamedOnnxValue.CreateFromTensor("input_ids", inputIds),
            NamedOnnxValue.CreateFromTensor("attention_mask", attentionMask),
        };

        if (_sessionInputNames.Contains("token_type_ids"))
        {
            inputs.Add(NamedOnnxValue.CreateFromTensor("token_type_ids", tokenTypeIds));
        }

        IReadOnlyList<EmbeddingResult> results;
        using (var outputs = _session.Run(inputs))
        {
            var lastHiddenState = outputs.First(o => o.Name == _outputName).AsTensor<float>();
            results = PoolAndNormalize(lastHiddenState, attentionMask, encoded, batchSize, sequenceLength);
        }

        return Task.FromResult(results);
    }

    /// <summary>Mean pooling over real (non-padding) tokens, then optional L2 normalization.</summary>
    private EmbeddingResult[] PoolAndNormalize(
        Tensor<float> lastHiddenState,
        DenseTensor<long> attentionMask,
        List<IReadOnlyList<int>> encoded,
        int batchSize,
        int sequenceLength)
    {
        var hiddenSize = lastHiddenState.Dimensions[2];
        var results = new EmbeddingResult[batchSize];

        for (var b = 0; b < batchSize; b++)
        {
            var pooled = new float[hiddenSize];
            var tokenCount = encoded[b].Count;

            for (var s = 0; s < sequenceLength; s++)
            {
                if (attentionMask[b, s] == 0)
                {
                    continue;
                }

                for (var h = 0; h < hiddenSize; h++)
                {
                    pooled[h] += lastHiddenState[b, s, h];
                }
            }

            if (tokenCount > 0)
            {
                for (var h = 0; h < hiddenSize; h++)
                {
                    pooled[h] /= tokenCount;
                }
            }

            var expectedDimensions = _expectedDimensions ?? _observedDimensions;
            if (expectedDimensions is not null && expectedDimensions.Value != hiddenSize)
            {
                throw new EmbeddingDimensionMismatchException(Provider, Model, expectedDimensions.Value, hiddenSize);
            }

            _observedDimensions ??= hiddenSize;

            if (_normalize)
            {
                VectorMath.NormalizeInPlace(pooled);
            }

            results[b] = new EmbeddingResult(pooled, Provider, Model, hiddenSize);
        }

        return results;
    }

    public void Dispose()
    {
        _session.Dispose();
    }
}
