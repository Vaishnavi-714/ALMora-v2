using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ALMora.Shared.Contracts;
using ALMora.Shared.Data;
using ALMora.Shared.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace ALMora.Worker.Messaging;

/// <summary>
/// Base RabbitMQ consumer that handles message deserialization, idempotency,
/// and error handling with DLQ support.
/// </summary>
public abstract class AgentConsumerBase<TPayload> : BackgroundService
{
    protected readonly IServiceScopeFactory ScopeFactory;
    protected readonly ILogger Logger;
    protected readonly RabbitMqSettings RabbitSettings;

    private IConnection? _connection;
    private IModel? _channel;

    protected abstract string QueueName { get; }
    protected abstract string AgentName { get; }

    protected AgentConsumerBase(
        IServiceScopeFactory scopeFactory,
        IOptions<RabbitMqSettings> rabbitSettings,
        ILogger logger)
    {
        ScopeFactory = scopeFactory;
        Logger = logger;
        RabbitSettings = rabbitSettings.Value;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Wait a bit for RabbitMQ to be ready
        await Task.Delay(5000, stoppingToken);

        var factory = new ConnectionFactory
        {
            HostName = RabbitSettings.HostName,
            Port = RabbitSettings.Port,
            UserName = RabbitSettings.UserName,
            Password = RabbitSettings.Password,
            VirtualHost = RabbitSettings.VirtualHost,
            DispatchConsumersAsync = true,
            AutomaticRecoveryEnabled = true,
            RequestedHeartbeat = TimeSpan.FromSeconds(60)
        };

        var retries = 0;
        while (!stoppingToken.IsCancellationRequested && retries < 10)
        {
            try
            {
                _connection = factory.CreateConnection();
                _channel = _connection.CreateModel();
                _channel.BasicQos(0, 1, false);

                Logger.LogInformation("[{Agent}] Connected to RabbitMQ, consuming queue {Queue}", AgentName, QueueName);
                break;
            }
            catch (Exception ex)
            {
                retries++;
                Logger.LogWarning(ex, "[{Agent}] Failed to connect to RabbitMQ (attempt {Attempt}/10)", AgentName, retries);
                await Task.Delay(3000 * retries, stoppingToken);
            }
        }

        if (_channel == null) return;

        var consumer = new AsyncEventingBasicConsumer(_channel);
        consumer.Received += async (_, ea) =>
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var messageId = Guid.Empty;

            try
            {
                var body = Encoding.UTF8.GetString(ea.Body.ToArray());
                var envelope = JsonSerializer.Deserialize<A2AEnvelope<TPayload>>(body);

                if (envelope == null)
                {
                    Logger.LogWarning("[{Agent}] Failed to deserialize message, nacking", AgentName);
                    _channel.BasicNack(ea.DeliveryTag, false, false);
                    return;
                }

                messageId = envelope.MessageId;

                // Idempotency check
                using var scope = ScopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AlMoraDbContext>();

                if (await db.ProcessedMessages.AnyAsync(p => p.MessageId == messageId, stoppingToken))
                {
                    Logger.LogInformation("[{Agent}] Message {MessageId} already processed, skipping", AgentName, messageId);
                    _channel.BasicAck(ea.DeliveryTag, false);
                    return;
                }

                Logger.LogInformation("[{Agent}] Processing message {MessageId} for job {JobId}, traceId={TraceId}",
                    AgentName, messageId, envelope.JobId, envelope.TraceId);

                // Process message
                await ProcessMessageAsync(envelope, scope.ServiceProvider, stoppingToken);

                // Mark as processed
                db.ProcessedMessages.Add(new ProcessedMessage
                {
                    MessageId = messageId,
                    Agent = AgentName
                });
                await db.SaveChangesAsync(stoppingToken);

                _channel.BasicAck(ea.DeliveryTag, false);

                sw.Stop();
                Logger.LogInformation("[{Agent}] Processed {MessageId} in {Elapsed}ms", AgentName, messageId, sw.ElapsedMilliseconds);
            }
            catch (Exception ex)
            {
                sw.Stop();
                Logger.LogError(ex, "[{Agent}] Error processing message {MessageId} after {Elapsed}ms", AgentName, messageId, sw.ElapsedMilliseconds);

                // Nack to DLQ
                _channel.BasicNack(ea.DeliveryTag, false, false);

                // Try to publish failure event
                try
                {
                    using var scope = ScopeFactory.CreateScope();
                    var publisher = scope.ServiceProvider.GetRequiredService<ALMora.Shared.Infrastructure.IMessagePublisher>();
                    // Extract jobId from the raw message
                    var rawBody = Encoding.UTF8.GetString(ea.Body.ToArray());
                    var baseEnvelope = JsonSerializer.Deserialize<A2AEnvelopeBase>(rawBody);
                    if (baseEnvelope != null)
                    {
                        await publisher.PublishJobFailedAsync(
                            baseEnvelope.JobId, baseEnvelope.TraceId, ex.Message, AgentName, QueueName, stoppingToken);
                    }
                }
                catch { /* Best effort */ }
            }
        };

        _channel.BasicConsume(QueueName, false, consumer);

        // Keep alive
        while (!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(1000, stoppingToken);
        }
    }

    protected abstract Task ProcessMessageAsync(A2AEnvelope<TPayload> envelope, IServiceProvider services, CancellationToken ct);

    protected async Task NotifyApiAsync(IServiceProvider services, Guid jobId, string endpoint, object payload, CancellationToken ct)
    {
        try
        {
            var apiSettings = services.GetRequiredService<IOptions<ApiSettings>>().Value;
            var httpFactory = services.GetRequiredService<IHttpClientFactory>();
            var http = httpFactory.CreateClient("ApiClient");
            http.BaseAddress = new Uri(apiSettings.WorkerCallbackBaseUrl);

            var response = await http.PostAsJsonAsync($"/internal/jobs/{jobId}/events/{endpoint}", payload, ct);
            response.EnsureSuccessStatusCode();
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "[{Agent}] Failed to notify API for job {JobId}, endpoint {Endpoint}", AgentName, jobId, endpoint);
        }
    }

    public override void Dispose()
    {
        _channel?.Dispose();
        _connection?.Dispose();
        base.Dispose();
    }
}
