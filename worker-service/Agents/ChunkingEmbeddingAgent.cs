using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ALMora.Shared.Contracts;
using ALMora.Shared.Data;
using ALMora.Shared.Data.Entities;
using ALMora.Shared.Infrastructure;
using ALMora.Worker.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Pgvector;

namespace ALMora.Worker.Agents;

/// <summary>
/// Agent 3: Chunking + Embedding Agent
/// Splits extracted text into chunks (800-1200 chars, 150 overlap),
/// generates embeddings via Ollama, and stores in pgvector.
/// </summary>
public class ChunkingEmbeddingAgent : AgentConsumerBase<ExtractionCompletedPayload>
{
    protected override string QueueName => QueueNames.ChunkingEmbedding;
    protected override string AgentName => "ChunkingEmbeddingAgent";

    public ChunkingEmbeddingAgent(IServiceScopeFactory scopeFactory, IOptions<RabbitMqSettings> rabbitSettings, ILogger<ChunkingEmbeddingAgent> logger)
        : base(scopeFactory, rabbitSettings, logger) { }

    protected override async Task ProcessMessageAsync(A2AEnvelope<ExtractionCompletedPayload> envelope, IServiceProvider services, CancellationToken ct)
    {
        var db = services.GetRequiredService<AlMoraDbContext>();
        var ollama = services.GetRequiredService<IOllamaClient>();
        var publisher = services.GetRequiredService<IMessagePublisher>();
        var chunkSettings = services.GetRequiredService<IOptions<ChunkingSettings>>().Value;
        var payload = envelope.Payload;

        Logger.LogInformation("[ChunkingEmbeddingAgent] Processing {PageCount} pages for source {SourceId}, job {JobId}",
            payload.Pages.Count, payload.SourceId, payload.JobId);

        // Notify stage change
        await NotifyApiAsync(services, payload.JobId, "stage-changed",
            new { stage = "ChunkingEmbedding", status = "Processing" }, ct);

        var chunkIds = new List<Guid>();

        foreach (var page in payload.Pages)
        {
            var textChunks = SplitIntoChunks(page.Text, chunkSettings.ChunkSize, chunkSettings.ChunkOverlap);

            foreach (var chunkText in textChunks)
            {
                if (string.IsNullOrWhiteSpace(chunkText)) continue;

                var chunkHash = ComputeHash(chunkText);

                // Check for duplicates
                var exists = await db.ExtractedChunks.AnyAsync(
                    c => c.JobId == payload.JobId && c.SourceId == payload.SourceId && c.ChunkHash == chunkHash, ct);
                if (exists)
                {
                    Logger.LogDebug("[ChunkingEmbeddingAgent] Skipping duplicate chunk (hash={Hash})", chunkHash);
                    continue;
                }

                // Generate embedding
                float[] embedding;
                try
                {
                    embedding = await ollama.GetEmbeddingAsync(chunkText, ct);
                }
                catch (Exception ex)
                {
                    Logger.LogWarning(ex, "[ChunkingEmbeddingAgent] Embedding generation failed for chunk, storing without embedding");
                    embedding = Array.Empty<float>();
                }

                var chunk = new ExtractedChunk
                {
                    JobId = payload.JobId,
                    SourceId = payload.SourceId,
                    PageIndex = page.PageIndex,
                    ChunkText = chunkText,
                    ChunkHash = chunkHash,
                    Embedding = embedding.Length > 0 ? new Vector(embedding) : null
                };

                db.ExtractedChunks.Add(chunk);
                chunkIds.Add(chunk.ChunkId);
            }
        }

        await db.SaveChangesAsync(ct);
        Logger.LogInformation("[ChunkingEmbeddingAgent] Stored {Count} chunks with embeddings for source {SourceId}", chunkIds.Count, payload.SourceId);

        // Publish ChunkingEmbeddingCompleted -> cleaning queue
        var completedEnvelope = new A2AEnvelope<ChunkingEmbeddingCompletedPayload>
        {
            JobId = payload.JobId,
            TraceId = envelope.TraceId,
            Agent = AgentName,
            Type = MessageTypes.ChunkingEmbeddingCompleted,
            Payload = new ChunkingEmbeddingCompletedPayload(payload.JobId, payload.SourceId, chunkIds)
        };

        await publisher.PublishAsync(QueueNames.Cleaning, completedEnvelope, ct);
    }

    private static List<string> SplitIntoChunks(string text, int chunkSize, int overlap)
    {
        var chunks = new List<string>();
        if (string.IsNullOrWhiteSpace(text)) return chunks;

        var start = 0;
        while (start < text.Length)
        {
            var length = Math.Min(chunkSize, text.Length - start);
            var chunk = text.Substring(start, length);

            // Try to break at sentence or word boundary
            if (start + length < text.Length && length == chunkSize)
            {
                var lastPeriod = chunk.LastIndexOf('.');
                var lastNewline = chunk.LastIndexOf('\n');
                var lastSpace = chunk.LastIndexOf(' ');
                var breakPoint = Math.Max(lastPeriod, Math.Max(lastNewline, lastSpace));

                if (breakPoint > chunkSize / 2)
                {
                    chunk = chunk[..(breakPoint + 1)];
                    length = breakPoint + 1;
                }
            }

            chunks.Add(chunk.Trim());
            start += length - overlap;

            if (start <= 0) start = length; // Prevent infinite loop
        }

        return chunks;
    }

    private static string ComputeHash(string text)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(text));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}
