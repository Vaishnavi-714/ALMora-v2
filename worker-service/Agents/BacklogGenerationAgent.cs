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

namespace ALMora.Worker.Agents;

/// <summary>
/// Agent 5: Backlog Generation Agent
/// Uses qwen2.5:3b-instruct with RAG (pgvector retrieval) to generate PBIs
/// strictly from evidence with full citations.
/// </summary>
public class BacklogGenerationAgent : AgentConsumerBase<CleaningCompletedPayload>
{
    protected override string QueueName => QueueNames.Backlog;
    protected override string AgentName => "BacklogGenerationAgent";

    private const string BacklogSystemPrompt = @"You are a requirements analyst. Generate Product Backlog Items (PBIs) strictly from the provided context chunks.

CRITICAL RULES:
1. ONLY use the provided context chunks to generate PBIs. Do NOT invent requirements.
2. Every field MUST be supported by evidence from the chunks.
3. Cite every claim with chunkId, sourceId, pageIndex, and snippet.
4. If a field cannot be supported by evidence, set status to ""insufficient_evidence"" and describe in missingInfo.
5. Output ONLY valid JSON conforming to the schema below.

OUTPUT FORMAT (JSON only):
{
  ""pbis"": [
    {
      ""title"": ""string"",
      ""description"": ""string"",
      ""acceptanceCriteria"": [""string""],
      ""priority"": ""Must|Should|Could|Wont"",
      ""size"": ""S|M|L|XL"",
      ""dependencies"": [""string""],
      ""confidenceScore"": 0.0-1.0,
      ""evidence"": [{""chunkId"":""string"",""sourceId"":""string"",""pageIndex"":0,""snippet"":""string""}],
      ""fieldEvidence"": {
        ""title"": [{""chunkId"":""string"",""sourceId"":""string"",""pageIndex"":0,""snippet"":""string""}],
        ""description"": [],
        ""acceptanceCriteria"": [],
        ""dependencies"": []
      },
      ""status"": ""generated|insufficient_evidence"",
      ""missingInfo"": [""string""]
    }
  ]
}

Output ONLY valid JSON. No markdown, no explanation.";

    public BacklogGenerationAgent(IServiceScopeFactory scopeFactory, IOptions<RabbitMqSettings> rabbitSettings, ILogger<BacklogGenerationAgent> logger)
        : base(scopeFactory, rabbitSettings, logger) { }

    protected override async Task ProcessMessageAsync(A2AEnvelope<CleaningCompletedPayload> envelope, IServiceProvider services, CancellationToken ct)
    {
        var db = services.GetRequiredService<AlMoraDbContext>();
        var ollama = services.GetRequiredService<IOllamaClient>();
        var vectorSearch = services.GetRequiredService<IVectorSearchService>();
        var publisher = services.GetRequiredService<IMessagePublisher>();
        var ollamaSettings = services.GetRequiredService<IOptions<OllamaSettings>>().Value;
        var vectorSettings = services.GetRequiredService<IOptions<VectorSearchSettings>>().Value;
        var payload = envelope.Payload;

        Logger.LogInformation("[BacklogGenerationAgent] Generating backlog for job {JobId}", payload.JobId);

        await NotifyApiAsync(services, payload.JobId, "stage-changed",
            new { stage = "GeneratingBacklog", status = "Processing" }, ct);

        // Get all cleaned chunks for this job
        var allChunks = await db.ExtractedChunks
            .Where(c => c.JobId == payload.JobId)
            .AsNoTracking()
            .ToListAsync(ct);

        if (allChunks.Count == 0)
        {
            Logger.LogWarning("[BacklogGenerationAgent] No chunks found for job {JobId}", payload.JobId);
            return;
        }

        // Build a combined query for RAG retrieval
        var queryText = string.Join(" ", allChunks
            .Select(c => c.CleanedText ?? c.ChunkText)
            .Take(5)
            .Select(t => t.Length > 200 ? t[..200] : t));

        // Get embedding for the query
        float[] queryEmbedding;
        try
        {
            queryEmbedding = await ollama.GetEmbeddingAsync(queryText, ct);
        }
        catch
        {
            // Fallback: use all chunks directly
            queryEmbedding = Array.Empty<float>();
        }

        // Retrieve top-K relevant chunks via vector search
        List<ExtractedChunk> relevantChunks;
        if (queryEmbedding.Length > 0)
        {
            relevantChunks = await vectorSearch.SearchSimilarChunksAsync(payload.JobId, queryEmbedding, vectorSettings.TopK, ct);
            // Also include any chunks not found by vector search
            var relevantIds = relevantChunks.Select(c => c.ChunkId).ToHashSet();
            var remaining = allChunks.Where(c => !relevantIds.Contains(c.ChunkId)).Take(5).ToList();
            relevantChunks.AddRange(remaining);
        }
        else
        {
            relevantChunks = allChunks;
        }

        // Build context for LLM
        var contextChunks = relevantChunks.Select(c => new
        {
            chunkId = c.ChunkId.ToString(),
            sourceId = c.SourceId.ToString(),
            pageIndex = c.PageIndex,
            text = c.CleanedText ?? c.ChunkText
        }).ToList();

        var contextJson = JsonSerializer.Serialize(contextChunks, new JsonSerializerOptions { WriteIndented = true });
        var prompt = $"Based on the following context chunks, generate Product Backlog Items with full evidence citations:\n\n{contextJson}";

        // Generate PBIs
        var response = await ollama.GenerateAsync(ollamaSettings.GenerationModel, prompt, BacklogSystemPrompt, ct);

        BacklogLlmOutput? llmOutput;
        try
        {
            llmOutput = JsonSerializer.Deserialize<BacklogLlmOutput>(response);
        }
        catch (JsonException ex)
        {
            Logger.LogError(ex, "[BacklogGenerationAgent] Failed to parse LLM JSON response for job {JobId}", payload.JobId);
            llmOutput = null;
        }

        var pbiIds = new List<Guid>();
        var traceLinkIds = new List<Guid>();

        if (llmOutput?.Pbis != null)
        {
            foreach (var pbiItem in llmOutput.Pbis)
            {
                var pbiStatus = pbiItem.Status?.ToLowerInvariant() == "insufficient_evidence"
                    ? PbiStatus.InsufficientEvidence
                    : PbiStatus.Generated;

                // Validate evidence exists
                if (pbiStatus == PbiStatus.Generated && (pbiItem.Evidence == null || pbiItem.Evidence.Count == 0))
                {
                    pbiStatus = PbiStatus.InsufficientEvidence;
                }

                var pbi = new Pbi
                {
                    JobId = payload.JobId,
                    Title = pbiItem.Title ?? "Untitled PBI",
                    Description = pbiItem.Description ?? "",
                    AcceptanceCriteriaJson = JsonSerializer.Serialize(pbiItem.AcceptanceCriteria ?? new List<string>()),
                    Priority = ParsePriority(pbiItem.Priority),
                    Size = ParseSize(pbiItem.Size),
                    DependenciesJson = JsonSerializer.Serialize(pbiItem.Dependencies ?? new List<string>()),
                    ConfidenceScore = pbiItem.ConfidenceScore,
                    Status = pbiStatus
                };

                db.Pbis.Add(pbi);
                pbiIds.Add(pbi.PbiId);

                // Create trace links from evidence
                if (pbiItem.Evidence != null)
                {
                    foreach (var evidence in pbiItem.Evidence)
                    {
                        if (Guid.TryParse(evidence.ChunkId, out var evidenceChunkId) &&
                            Guid.TryParse(evidence.SourceId, out var evidenceSourceId))
                        {
                            var traceLink = new TraceLink
                            {
                                PbiId = pbi.PbiId,
                                ChunkId = evidenceChunkId,
                                SourceId = evidenceSourceId,
                                PageIndex = evidence.PageIndex,
                                EvidenceSnippet = evidence.Snippet ?? ""
                            };
                            db.TraceLinks.Add(traceLink);
                            traceLinkIds.Add(traceLink.TraceId);
                        }
                    }
                }
            }

            await db.SaveChangesAsync(ct);
            Logger.LogInformation("[BacklogGenerationAgent] Generated {PbiCount} PBIs with {LinkCount} trace links for job {JobId}",
                pbiIds.Count, traceLinkIds.Count, payload.JobId);
        }
        else
        {
            Logger.LogWarning("[BacklogGenerationAgent] LLM returned null/invalid output for job {JobId}", payload.JobId);
        }

        // Notify API
        await NotifyApiAsync(services, payload.JobId, "backlog-ready",
            new { pbiCount = pbiIds.Count }, ct);

        // Publish BacklogGenerationCompleted -> tests queue
        var completedEnvelope = new A2AEnvelope<BacklogGenerationCompletedPayload>
        {
            JobId = payload.JobId,
            TraceId = envelope.TraceId,
            Agent = AgentName,
            Type = MessageTypes.BacklogGenerationCompleted,
            Payload = new BacklogGenerationCompletedPayload(payload.JobId, pbiIds, traceLinkIds)
        };

        await publisher.PublishAsync(QueueNames.Tests, completedEnvelope, ct);
    }

    private static Priority ParsePriority(string? value) => value?.ToLowerInvariant() switch
    {
        "must" => Priority.Must,
        "should" => Priority.Should,
        "could" => Priority.Could,
        "wont" or "won't" => Priority.Wont,
        _ => Priority.Should
    };

    private static PbiSize ParseSize(string? value) => value?.ToUpperInvariant() switch
    {
        "S" => PbiSize.S,
        "M" => PbiSize.M,
        "L" => PbiSize.L,
        "XL" => PbiSize.XL,
        _ => PbiSize.M
    };
}
