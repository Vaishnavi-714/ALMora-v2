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
/// Agent 6: Test Generation Agent
/// Generates test cases for each PBI using qwen2.5:3b-instruct with RAG.
/// Each test step must cite evidence (chunk/page/source).
/// </summary>
public class TestGenerationAgent : AgentConsumerBase<BacklogGenerationCompletedPayload>
{
    protected override string QueueName => QueueNames.Tests;
    protected override string AgentName => "TestGenerationAgent";

    private const string TestSystemPrompt = @"You are a QA engineer. Generate test cases for the given Product Backlog Item using the provided context chunks.

CRITICAL RULES:
1. ONLY use the provided context chunks. Do NOT invent test scenarios.
2. Each test step MUST reference evidence with chunkId, sourceId, pageIndex, snippet.
3. Generate tests for: Functional, Negative, Integration, Edge cases.
4. If a step cannot be supported by evidence, set status to ""insufficient_evidence"".
5. Output ONLY valid JSON.

OUTPUT FORMAT (JSON only):
{
  ""tests"": [
    {
      ""pbiId"": ""string"",
      ""title"": ""string"",
      ""type"": ""Functional|Negative|Integration|Edge"",
      ""steps"": [
        { ""step"": ""string"", ""evidence"": [{""chunkId"":""string"",""sourceId"":""string"",""pageIndex"":0,""snippet"":""string""}] }
      ],
      ""expected"": [
        { ""outcome"": ""string"", ""evidence"": [{""chunkId"":""string"",""sourceId"":""string"",""pageIndex"":0,""snippet"":""string""}] }
      ],
      ""status"": ""generated|insufficient_evidence"",
      ""missingInfo"": [""string""]
    }
  ]
}

Output ONLY valid JSON. No markdown, no explanation.";

    public TestGenerationAgent(IServiceScopeFactory scopeFactory, IOptions<RabbitMqSettings> rabbitSettings, ILogger<TestGenerationAgent> logger)
        : base(scopeFactory, rabbitSettings, logger) { }

    protected override async Task ProcessMessageAsync(A2AEnvelope<BacklogGenerationCompletedPayload> envelope, IServiceProvider services, CancellationToken ct)
    {
        var db = services.GetRequiredService<AlMoraDbContext>();
        var ollama = services.GetRequiredService<IOllamaClient>();
        var vectorSearch = services.GetRequiredService<IVectorSearchService>();
        var publisher = services.GetRequiredService<IMessagePublisher>();
        var ollamaSettings = services.GetRequiredService<IOptions<OllamaSettings>>().Value;
        var payload = envelope.Payload;

        Logger.LogInformation("[TestGenerationAgent] Generating tests for {PbiCount} PBIs, job {JobId}",
            payload.PbiIds.Count, payload.JobId);

        await NotifyApiAsync(services, payload.JobId, "stage-changed",
            new { stage = "GeneratingTests", status = "Processing" }, ct);

        var allTestIds = new List<Guid>();
        var allTraceLinkIds = new List<Guid>();

        foreach (var pbiId in payload.PbiIds)
        {
            var pbi = await db.Pbis.AsNoTracking().FirstOrDefaultAsync(p => p.PbiId == pbiId, ct);
            if (pbi == null)
            {
                Logger.LogWarning("[TestGenerationAgent] PBI {PbiId} not found, skipping", pbiId);
                continue;
            }

            // Get chunks referenced by this PBI's trace links
            var traceLinks = await db.TraceLinks
                .Where(tl => tl.PbiId == pbiId)
                .Include(tl => tl.Chunk)
                .AsNoTracking()
                .ToListAsync(ct);

            var supportingChunks = traceLinks.Select(tl => new
            {
                chunkId = tl.ChunkId.ToString(),
                sourceId = tl.SourceId.ToString(),
                pageIndex = tl.PageIndex,
                text = tl.Chunk.CleanedText ?? tl.Chunk.ChunkText
            }).ToList();

            // Optionally get additional relevant chunks via vector search
            if (supportingChunks.Count > 0)
            {
                var queryText = pbi.Title + " " + pbi.Description;
                try
                {
                    var embedding = await ollama.GetEmbeddingAsync(queryText, ct);
                    var additionalChunks = await vectorSearch.SearchSimilarChunksAsync(payload.JobId, embedding, 5, ct);

                    var existingIds = supportingChunks.Select(c => c.chunkId).ToHashSet();
                    foreach (var ac in additionalChunks.Where(c => !existingIds.Contains(c.ChunkId.ToString())))
                    {
                        supportingChunks.Add(new
                        {
                            chunkId = ac.ChunkId.ToString(),
                            sourceId = ac.SourceId.ToString(),
                            pageIndex = ac.PageIndex,
                            text = ac.CleanedText ?? ac.ChunkText
                        });
                    }
                }
                catch (Exception ex)
                {
                    Logger.LogWarning(ex, "[TestGenerationAgent] Failed to get additional chunks for PBI {PbiId}", pbiId);
                }
            }

            var contextJson = JsonSerializer.Serialize(new
            {
                pbi = new { pbiId = pbi.PbiId.ToString(), pbi.Title, pbi.Description, pbi.AcceptanceCriteriaJson },
                supportingChunks
            }, new JsonSerializerOptions { WriteIndented = true });

            var prompt = $"Generate test cases for this PBI with full evidence citations:\n\n{contextJson}";

            try
            {
                var response = await ollama.GenerateAsync(ollamaSettings.GenerationModel, prompt, TestSystemPrompt, ct);
                var llmOutput = JsonSerializer.Deserialize<TestGenerationLlmOutput>(response);

                if (llmOutput?.Tests != null)
                {
                    foreach (var testItem in llmOutput.Tests)
                    {
                        var testStatus = testItem.Status?.ToLowerInvariant() == "insufficient_evidence"
                            ? TestStatus.InsufficientEvidence
                            : TestStatus.Generated;

                        var testCase = new TestCase
                        {
                            JobId = payload.JobId,
                            PbiId = pbiId,
                            Title = testItem.Title ?? "Untitled Test",
                            StepsJson = JsonSerializer.Serialize(testItem.Steps ?? new List<TestStepLlm>()),
                            ExpectedJson = JsonSerializer.Serialize(testItem.Expected ?? new List<TestExpectedLlm>()),
                            Type = ParseTestType(testItem.Type),
                            Status = testStatus
                        };

                        db.TestCases.Add(testCase);
                        allTestIds.Add(testCase.TestId);

                        // Create trace links from step evidence
                        foreach (var step in testItem.Steps ?? Enumerable.Empty<TestStepLlm>())
                        {
                            foreach (var evidence in step.Evidence ?? Enumerable.Empty<EvidenceCitation>())
                            {
                                if (Guid.TryParse(evidence.ChunkId, out var chunkId) &&
                                    Guid.TryParse(evidence.SourceId, out var sourceId))
                                {
                                    // Check if trace link already exists for this PBI+chunk
                                    var exists = await db.TraceLinks.AnyAsync(
                                        t => t.PbiId == pbiId && t.ChunkId == chunkId, ct);
                                    if (!exists)
                                    {
                                        var traceLink = new TraceLink
                                        {
                                            PbiId = pbiId,
                                            ChunkId = chunkId,
                                            SourceId = sourceId,
                                            PageIndex = evidence.PageIndex,
                                            EvidenceSnippet = evidence.Snippet ?? ""
                                        };
                                        db.TraceLinks.Add(traceLink);
                                        allTraceLinkIds.Add(traceLink.TraceId);
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "[TestGenerationAgent] Failed to generate tests for PBI {PbiId}", pbiId);
            }
        }

        await db.SaveChangesAsync(ct);
        Logger.LogInformation("[TestGenerationAgent] Generated {TestCount} tests with {LinkCount} trace links for job {JobId}",
            allTestIds.Count, allTraceLinkIds.Count, payload.JobId);

        // Notify API
        await NotifyApiAsync(services, payload.JobId, "tests-ready",
            new { testCount = allTestIds.Count }, ct);

        // Publish TestGenerationCompleted -> traceability queue
        var completedEnvelope = new A2AEnvelope<TestGenerationCompletedPayload>
        {
            JobId = payload.JobId,
            TraceId = envelope.TraceId,
            Agent = AgentName,
            Type = MessageTypes.TestGenerationCompleted,
            Payload = new TestGenerationCompletedPayload(payload.JobId, allTestIds, allTraceLinkIds)
        };

        await publisher.PublishAsync(QueueNames.Traceability, completedEnvelope, ct);
    }

    private static TestType ParseTestType(string? value) => value?.ToLowerInvariant() switch
    {
        "functional" => TestType.Functional,
        "negative" => TestType.Negative,
        "integration" => TestType.Integration,
        "edge" => TestType.Edge,
        _ => TestType.Functional
    };
}
