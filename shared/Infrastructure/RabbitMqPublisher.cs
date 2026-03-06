using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using ALMora.Shared.Contracts;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Polly;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

namespace ALMora.Shared.Infrastructure;

public interface IMessagePublisher
{
    Task PublishAsync<TPayload>(string queue, A2AEnvelope<TPayload> envelope, CancellationToken ct = default);
    Task PublishJobFailedAsync(Guid jobId, string traceId, string error, string failedAgent, string failedStage, CancellationToken ct = default);
}

public class RabbitMqPublisher : IMessagePublisher, IDisposable
{
    private readonly IConnection _connection;
    private readonly IModel _channel;
    private readonly ILogger<RabbitMqPublisher> _logger;

    // Maximum number of connection attempts on startup.
    private const int MaxRetries = 10;

    public RabbitMqPublisher(IOptions<RabbitMqSettings> settings, ILogger<RabbitMqPublisher> logger)
    {
        _logger = logger;
        var cfg = settings.Value;

        var factory = new ConnectionFactory
        {
            HostName = cfg.HostName,
            Port = cfg.Port,
            UserName = cfg.UserName,
            Password = cfg.Password,
            VirtualHost = cfg.VirtualHost,
            DispatchConsumersAsync = true,
            AutomaticRecoveryEnabled = true,          // Handles transient drops after startup
            NetworkRecoveryInterval = TimeSpan.FromSeconds(5),
            RequestedHeartbeat = TimeSpan.FromSeconds(300)
        };

        // ── Retry policy: exponential back-off capped at 30 s ──────────────
        // BrokerUnreachableException is thrown when the broker is not yet
        // accepting TCP connections. SocketException covers host-not-found
        // races during very early container startup.
        var retryPolicy = Policy
            .Handle<BrokerUnreachableException>()
            .Or<SocketException>()
            .WaitAndRetry(
                retryCount: MaxRetries,
                sleepDurationProvider: attempt =>
                    TimeSpan.FromSeconds(Math.Min(Math.Pow(2, attempt), 30)),
                onRetry: (ex, delay, attempt, _) =>
                    _logger.LogWarning(
                        ex,
                        "RabbitMQ not ready (attempt {Attempt}/{Max}), retrying in {Delay:N0}s — {Message}",
                        attempt, MaxRetries, delay.TotalSeconds, ex.Message));

        // Execute returns the (connection, channel) tuple or re-throws.
        (_connection, _channel) = retryPolicy.Execute(() =>
        {
            var conn = factory.CreateConnection();
            var ch   = conn.CreateModel();
            return (conn, ch);
        });

        // ── Declare all queues with Dead-Letter-Queue (DLQ) binding ────────
        var queues = new[]
        {
            QueueNames.Ingestion, QueueNames.Extraction, QueueNames.ChunkingEmbedding,
            QueueNames.Cleaning, QueueNames.Backlog, QueueNames.Tests,
            QueueNames.Traceability, QueueNames.JobFailed
        };

        foreach (var queue in queues)
        {
            var dlqName = QueueNames.Dlq(queue);

            // DLQ first
            _channel.QueueDeclare(dlqName, durable: true, exclusive: false, autoDelete: false);

            // Main queue with DLQ binding
            var args = new Dictionary<string, object>
            {
                { "x-dead-letter-exchange",    "" },
                { "x-dead-letter-routing-key", dlqName }
            };

            _channel.QueueDeclare(queue, durable: true, exclusive: false, autoDelete: false, arguments: args);
        }

        _logger.LogInformation("RabbitMQ publisher initialized, all queues declared");
    }

    public Task PublishAsync<TPayload>(string queue, A2AEnvelope<TPayload> envelope, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(envelope, new JsonSerializerOptions { WriteIndented = false });
        var body = Encoding.UTF8.GetBytes(json);

        var properties = _channel.CreateBasicProperties();
        properties.Persistent    = true;
        properties.MessageId     = envelope.MessageId.ToString();
        properties.CorrelationId = envelope.TraceId;
        properties.ContentType   = "application/json";

        _channel.BasicPublish("", queue, properties, body);

        _logger.LogInformation(
            "Published {Type} to {Queue} for job {JobId}, messageId={MessageId}",
            envelope.Type, queue, envelope.JobId, envelope.MessageId);

        return Task.CompletedTask;
    }

    public Task PublishJobFailedAsync(Guid jobId, string traceId, string error, string failedAgent, string failedStage, CancellationToken ct = default)
    {
        var envelope = new A2AEnvelope<JobFailedPayload>
        {
            JobId   = jobId,
            TraceId = traceId,
            Agent   = failedAgent,
            Type    = MessageTypes.JobFailed,
            Payload = new JobFailedPayload(jobId, error, failedAgent, failedStage)
        };

        return PublishAsync(QueueNames.JobFailed, envelope, ct);
    }

    public void Dispose()
    {
        _channel?.Dispose();
        _connection?.Dispose();
    }
}
