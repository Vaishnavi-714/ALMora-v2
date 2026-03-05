using System.Text;
using System.Text.Json;
using ALMora.Shared.Contracts;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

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
            DispatchConsumersAsync = true
        };

        _connection = factory.CreateConnection();
        _channel = _connection.CreateModel();

        // Declare all queues with DLQ
        var queues = new[]
        {
            QueueNames.Ingestion, QueueNames.Extraction, QueueNames.ChunkingEmbedding,
            QueueNames.Cleaning, QueueNames.Backlog, QueueNames.Tests,
            QueueNames.Traceability, QueueNames.JobFailed
        };

        foreach (var queue in queues)
        {
            var dlqName = QueueNames.Dlq(queue);

            // Declare DLQ first
            _channel.QueueDeclare(dlqName, durable: true, exclusive: false, autoDelete: false);

            // Declare main queue with DLQ binding
            var args = new Dictionary<string, object>
            {
                { "x-dead-letter-exchange", "" },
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
        properties.Persistent = true;
        properties.MessageId = envelope.MessageId.ToString();
        properties.CorrelationId = envelope.TraceId;
        properties.ContentType = "application/json";

        _channel.BasicPublish("", queue, properties, body);

        _logger.LogInformation("Published {Type} to {Queue} for job {JobId}, messageId={MessageId}",
            envelope.Type, queue, envelope.JobId, envelope.MessageId);

        return Task.CompletedTask;
    }

    public Task PublishJobFailedAsync(Guid jobId, string traceId, string error, string failedAgent, string failedStage, CancellationToken ct = default)
    {
        var envelope = new A2AEnvelope<JobFailedPayload>
        {
            JobId = jobId,
            TraceId = traceId,
            Agent = failedAgent,
            Type = MessageTypes.JobFailed,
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
