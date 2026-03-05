using System.Text.Json.Serialization;

namespace ALMora.Shared.Contracts;

/// <summary>
/// Common A2A message envelope used for all inter-agent communication via RabbitMQ.
/// </summary>
public record A2AEnvelope<TPayload>
{
    [JsonPropertyName("messageId")]
    public Guid MessageId { get; init; } = Guid.NewGuid();

    [JsonPropertyName("timestamp")]
    public DateTime Timestamp { get; init; } = DateTime.UtcNow;

    [JsonPropertyName("traceId")]
    public string TraceId { get; init; } = string.Empty;

    [JsonPropertyName("jobId")]
    public Guid JobId { get; init; }

    [JsonPropertyName("agent")]
    public string Agent { get; init; } = string.Empty;

    [JsonPropertyName("type")]
    public string Type { get; init; } = string.Empty;

    [JsonPropertyName("payload")]
    public TPayload Payload { get; init; } = default!;
}

/// <summary>
/// Non-generic envelope for deserialization when payload type is unknown.
/// </summary>
public record A2AEnvelopeBase
{
    [JsonPropertyName("messageId")]
    public Guid MessageId { get; init; }

    [JsonPropertyName("timestamp")]
    public DateTime Timestamp { get; init; }

    [JsonPropertyName("traceId")]
    public string TraceId { get; init; } = string.Empty;

    [JsonPropertyName("jobId")]
    public Guid JobId { get; init; }

    [JsonPropertyName("agent")]
    public string Agent { get; init; } = string.Empty;

    [JsonPropertyName("type")]
    public string Type { get; init; } = string.Empty;
}
