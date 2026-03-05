using System.Text.Json;
using ALMora.Shared.Contracts;
using ALMora.Shared.Data;
using ALMora.Shared.Infrastructure;
using ALMora.Worker.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ALMora.Worker.Agents;

/// <summary>
/// Agent 4: Cleaning Agent
/// Uses gemma3:1b to normalize chunk text and extract requirement-like statements.
/// Stores cleaned text in ExtractedChunks.CleanedText column.
/// </summary>
public class CleaningAgent : AgentConsumerBase<ChunkingEmbeddingCompletedPayload>
{
    protected override string QueueName => QueueNames.Cleaning;
    protected override string AgentName => "CleaningAgent";

    private const string CleaningSystemPrompt = @"You are a document cleaning assistant. Your job is to clean and normalize raw text extracted from documents.

RULES:
- Remove noise: headers, footers, duplicate lines, email signatures, irrelevant text.
- Normalize formatting: fix spacing, capitalization, and punctuation.
- Identify requirement-like statements.
- Do NOT invent or add any new requirements not present in the input text.
- ONLY use the provided text; do not add external knowledge.

OUTPUT FORMAT (JSON only):
{
  ""cleanedText"": ""the cleaned text content"",
  ""requirements"": [""requirement statement 1"", ""requirement statement 2""],
  ""notes"": [""any notable observations""]
}

Output ONLY valid JSON. No markdown, no explanation.";

    public CleaningAgent(IServiceScopeFactory scopeFactory, IOptions<RabbitMqSettings> rabbitSettings, ILogger<CleaningAgent> logger)
        : base(scopeFactory, rabbitSettings, logger) { }

    protected override async Task ProcessMessageAsync(A2AEnvelope<ChunkingEmbeddingCompletedPayload> envelope, IServiceProvider services, CancellationToken ct)
    {
        var db = services.GetRequiredService<AlMoraDbContext>();
        var ollama = services.GetRequiredService<IOllamaClient>();
        var publisher = services.GetRequiredService<IMessagePublisher>();
        var ollamaSettings = services.GetRequiredService<IOptions<OllamaSettings>>().Value;
        var payload = envelope.Payload;

        Logger.LogInformation("[CleaningAgent] Cleaning {Count} chunks for source {SourceId}, job {JobId}",
            payload.ChunkIds.Count, payload.SourceId, payload.JobId);

        await NotifyApiAsync(services, payload.JobId, "stage-changed",
            new { stage = "Cleaning", status = "Processing" }, ct);

        var cleanedChunkIds = new List<Guid>();

        foreach (var chunkId in payload.ChunkIds)
        {
            var chunk = await db.ExtractedChunks.FindAsync(new object[] { chunkId }, ct);
            if (chunk == null)
            {
                Logger.LogWarning("[CleaningAgent] Chunk {ChunkId} not found, skipping", chunkId);
                continue;
            }

            try
            {
                var prompt = $"Clean the following text and extract requirements:\n\n{chunk.ChunkText}";

                var response = await ollama.GenerateAsync(ollamaSettings.CleaningModel, prompt, CleaningSystemPrompt, ct);

                var result = JsonSerializer.Deserialize<CleaningLlmOutput>(response);
                if (result != null && !string.IsNullOrWhiteSpace(result.CleanedText))
                {
                    chunk.CleanedText = result.CleanedText;
                    Logger.LogDebug("[CleaningAgent] Cleaned chunk {ChunkId}, found {ReqCount} requirements",
                        chunkId, result.Requirements?.Count ?? 0);
                }
                else
                {
                    // Fallback: use original text
                    chunk.CleanedText = chunk.ChunkText;
                    Logger.LogWarning("[CleaningAgent] Invalid LLM response for chunk {ChunkId}, using original text", chunkId);
                }
            }
            catch (Exception ex)
            {
                Logger.LogWarning(ex, "[CleaningAgent] Failed to clean chunk {ChunkId}, using original text", chunkId);
                chunk.CleanedText = chunk.ChunkText;
            }

            cleanedChunkIds.Add(chunkId);
        }

        await db.SaveChangesAsync(ct);
        Logger.LogInformation("[CleaningAgent] Cleaned {Count} chunks for source {SourceId}", cleanedChunkIds.Count, payload.SourceId);

        // Publish CleaningCompleted -> backlog queue
        var completedEnvelope = new A2AEnvelope<CleaningCompletedPayload>
        {
            JobId = payload.JobId,
            TraceId = envelope.TraceId,
            Agent = AgentName,
            Type = MessageTypes.CleaningCompleted,
            Payload = new CleaningCompletedPayload(payload.JobId, payload.SourceId, cleanedChunkIds)
        };

        await publisher.PublishAsync(QueueNames.Backlog, completedEnvelope, ct);
    }
}
