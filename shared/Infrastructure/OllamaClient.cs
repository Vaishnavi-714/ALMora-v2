using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ALMora.Shared.Contracts;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Polly;
using Polly.Retry;

namespace ALMora.Shared.Infrastructure;

public interface IOllamaClient
{
    Task<string> GenerateAsync(string model, string prompt, string systemPrompt, CancellationToken ct = default);
    Task<float[]> GetEmbeddingAsync(string text, CancellationToken ct = default);
    Task<bool> IsAvailableAsync(CancellationToken ct = default);
}

public class OllamaClient : IOllamaClient
{
    private readonly HttpClient _http;
    private readonly OllamaSettings _settings;
    private readonly ILogger<OllamaClient> _logger;
    private readonly ResiliencePipeline _retryPipeline;

    public OllamaClient(HttpClient http, IOptions<OllamaSettings> settings, ILogger<OllamaClient> logger)
    {
        _http = http;
        _settings = settings.Value;
        _logger = logger;
        _http.BaseAddress = new Uri(_settings.BaseUrl);
        _http.Timeout = TimeSpan.FromSeconds(_settings.TimeoutSeconds);

        _retryPipeline = new ResiliencePipelineBuilder()
            .AddRetry(new RetryStrategyOptions
            {
                MaxRetryAttempts = _settings.MaxRetries,
                Delay = TimeSpan.FromSeconds(2),
                BackoffType = DelayBackoffType.Exponential
            })
            .Build();
    }

    public async Task<string> GenerateAsync(string model, string prompt, string systemPrompt, CancellationToken ct = default)
    {
        return await _retryPipeline.ExecuteAsync(async token =>
        {
            _logger.LogDebug("Generating with model {Model}, prompt length {Length}", model, prompt.Length);

            var request = new OllamaGenerateRequest
            {
                Model = model,
                Prompt = prompt,
                System = systemPrompt,
                Stream = false,
                Format = "json"
            };

            var response = await _http.PostAsJsonAsync("/api/generate", request, token);
            response.EnsureSuccessStatusCode();

            var result = await response.Content.ReadFromJsonAsync<OllamaGenerateResponse>(cancellationToken: token);
            _logger.LogDebug("Generation completed, response length {Length}", result?.Response?.Length ?? 0);

            return result?.Response ?? throw new InvalidOperationException("Empty response from Ollama");
        }, ct);
    }

    public async Task<float[]> GetEmbeddingAsync(string text, CancellationToken ct = default)
    {
        return await _retryPipeline.ExecuteAsync(async token =>
        {
            var request = new OllamaEmbeddingRequest
            {
                Model = _settings.EmbeddingModel,
                Input = text
            };

            var response = await _http.PostAsJsonAsync("/api/embed", request, token);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Primary embedding model {Model} failed, trying fallback {Fallback}",
                    _settings.EmbeddingModel, _settings.FallbackEmbeddingModel);

                request = request with { Model = _settings.FallbackEmbeddingModel };
                response = await _http.PostAsJsonAsync("/api/embed", request, token);
                response.EnsureSuccessStatusCode();
            }

            var result = await response.Content.ReadFromJsonAsync<OllamaEmbeddingResponse>(cancellationToken: token);

            if (result?.Embeddings == null || result.Embeddings.Count == 0)
                throw new InvalidOperationException("Empty embeddings from Ollama");

            return result.Embeddings[0];
        }, ct);
    }

    public async Task<bool> IsAvailableAsync(CancellationToken ct = default)
    {
        try
        {
            var response = await _http.GetAsync("/api/tags", ct);
            return response.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }
}

// ─── Ollama Request/Response DTOs ─────────────────────────────────────

internal record OllamaGenerateRequest
{
    [JsonPropertyName("model")] public string Model { get; init; } = string.Empty;
    [JsonPropertyName("prompt")] public string Prompt { get; init; } = string.Empty;
    [JsonPropertyName("system")] public string System { get; init; } = string.Empty;
    [JsonPropertyName("stream")] public bool Stream { get; init; }
    [JsonPropertyName("format")] public string Format { get; init; } = string.Empty;
}

internal record OllamaGenerateResponse
{
    [JsonPropertyName("response")] public string Response { get; init; } = string.Empty;
    [JsonPropertyName("done")] public bool Done { get; init; }
}

internal record OllamaEmbeddingRequest
{
    [JsonPropertyName("model")] public string Model { get; init; } = string.Empty;
    [JsonPropertyName("input")] public string Input { get; init; } = string.Empty;
}

internal record OllamaEmbeddingResponse
{
    [JsonPropertyName("embeddings")] public List<float[]> Embeddings { get; init; } = new();
}
