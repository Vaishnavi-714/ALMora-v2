using ALMora.Shared.Contracts;
using ALMora.Shared.Data;
using ALMora.Shared.Infrastructure;
using ALMora.Worker.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ALMora.Worker.Agents;

/// <summary>
/// Agent 1: Ingestion Agent
/// Validates uploaded sources and publishes extraction requests.
/// </summary>
public class IngestionAgent : AgentConsumerBase<SourcesUploadedPayload>
{
    protected override string QueueName => QueueNames.Ingestion;
    protected override string AgentName => "IngestionAgent";

    public IngestionAgent(IServiceScopeFactory scopeFactory, IOptions<RabbitMqSettings> rabbitSettings, ILogger<IngestionAgent> logger)
        : base(scopeFactory, rabbitSettings, logger) { }

    protected override async Task ProcessMessageAsync(A2AEnvelope<SourcesUploadedPayload> envelope, IServiceProvider services, CancellationToken ct)
    {
        var publisher = services.GetRequiredService<IMessagePublisher>();
        var payload = envelope.Payload;

        Logger.LogInformation("[IngestionAgent] Processing {Count} sources for job {JobId}", payload.Sources.Count, payload.JobId);

        // Validate sources
        var supportedTypes = new HashSet<string> { "PDF", "MSG", "TXT", "PASTED_TEXT", "TRANSCRIPT" };

        if (payload.Sources.Count > 3)
        {
            Logger.LogWarning("[IngestionAgent] Job {JobId} has {Count} sources, exceeding max of 3", payload.JobId, payload.Sources.Count);
            await publisher.PublishJobFailedAsync(payload.JobId, envelope.TraceId,
                "Exceeded maximum of 3 sources per job", AgentName, "Ingestion", ct);
            return;
        }

        foreach (var source in payload.Sources)
        {
            if (!supportedTypes.Contains(source.FileType))
            {
                Logger.LogWarning("[IngestionAgent] Unsupported file type {FileType} for source {SourceId}", source.FileType, source.SourceId);
                await publisher.PublishJobFailedAsync(payload.JobId, envelope.TraceId,
                    $"Unsupported file type: {source.FileType}", AgentName, "Ingestion", ct);
                return;
            }
        }

        // Notify API of stage change
        await NotifyApiAsync(services, payload.JobId, "stage-changed",
            new { stage = "Extracting", status = "Processing" }, ct);

        // Publish extraction request for each source
        foreach (var source in payload.Sources)
        {
            var extractEnvelope = new A2AEnvelope<ExtractionRequestedPayload>
            {
                JobId = payload.JobId,
                TraceId = envelope.TraceId,
                Agent = AgentName,
                Type = MessageTypes.ExtractionRequested,
                Payload = new ExtractionRequestedPayload(
                    payload.JobId, source.SourceId, source.FileName, source.FileType, source.StoragePath)
            };

            await publisher.PublishAsync(QueueNames.Extraction, extractEnvelope, ct);
            Logger.LogInformation("[IngestionAgent] Published extraction request for source {SourceId} ({FileName})",
                source.SourceId, source.FileName);
        }
    }
}
