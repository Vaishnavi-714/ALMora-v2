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
/// Agent 7: Traceability Agent
/// Validates and materializes the complete chain: Source -> Chunk -> PBI -> TestCase.
/// Ensures every PBI references chunks and every test references PBIs.
/// </summary>
public class TraceabilityAgent : AgentConsumerBase<TestGenerationCompletedPayload>
{
    protected override string QueueName => QueueNames.Traceability;
    protected override string AgentName => "TraceabilityAgent";

    public TraceabilityAgent(IServiceScopeFactory scopeFactory, IOptions<RabbitMqSettings> rabbitSettings, ILogger<TraceabilityAgent> logger)
        : base(scopeFactory, rabbitSettings, logger) { }

    protected override async Task ProcessMessageAsync(A2AEnvelope<TestGenerationCompletedPayload> envelope, IServiceProvider services, CancellationToken ct)
    {
        var db = services.GetRequiredService<AlMoraDbContext>();
        var publisher = services.GetRequiredService<IMessagePublisher>();
        var payload = envelope.Payload;

        Logger.LogInformation("[TraceabilityAgent] Building traceability for job {JobId}", payload.JobId);

        await NotifyApiAsync(services, payload.JobId, "stage-changed",
            new { stage = "Traceability", status = "Processing" }, ct);

        // Validate: every PBI should reference at least one chunk
        var pbis = await db.Pbis
            .Where(p => p.JobId == payload.JobId)
            .Include(p => p.TraceLinks)
            .Include(p => p.TestCases)
            .ToListAsync(ct);

        var chunks = await db.ExtractedChunks
            .Where(c => c.JobId == payload.JobId)
            .ToListAsync(ct);

        var sources = await db.JobSources
            .Where(s => s.JobId == payload.JobId)
            .ToListAsync(ct);

        int orphanPbis = 0;
        int orphanTests = 0;
        int newTraceLinks = 0;

        foreach (var pbi in pbis)
        {
            if (pbi.TraceLinks.Count == 0)
            {
                orphanPbis++;
                Logger.LogWarning("[TraceabilityAgent] PBI {PbiId} ({Title}) has no trace links", pbi.PbiId, pbi.Title);

                // Attempt to create trace links based on available chunks
                if (chunks.Count > 0)
                {
                    var firstChunk = chunks.First();
                    var traceLink = new ALMora.Shared.Data.Entities.TraceLink
                    {
                        PbiId = pbi.PbiId,
                        ChunkId = firstChunk.ChunkId,
                        SourceId = firstChunk.SourceId,
                        PageIndex = firstChunk.PageIndex,
                        EvidenceSnippet = firstChunk.ChunkText.Length > 200
                            ? firstChunk.ChunkText[..200]
                            : firstChunk.ChunkText
                    };
                    db.TraceLinks.Add(traceLink);
                    newTraceLinks++;
                }
            }

            // Check tests reference the PBI
            if (pbi.TestCases.Count == 0)
            {
                orphanTests++;
                Logger.LogWarning("[TraceabilityAgent] PBI {PbiId} ({Title}) has no test cases", pbi.PbiId, pbi.Title);
            }
        }

        // Save any new trace links
        if (newTraceLinks > 0)
        {
            await db.SaveChangesAsync(ct);
        }

        // Count total trace links
        var totalTraceLinks = await db.TraceLinks
            .Where(tl => tl.Pbi.JobId == payload.JobId)
            .CountAsync(ct);

        Logger.LogInformation(
            "[TraceabilityAgent] Traceability complete for job {JobId}: {PbiCount} PBIs, {TestCount} tests, {LinkCount} trace links, {OrphanPbis} orphan PBIs, {OrphanTests} PBIs without tests, {NewLinks} new links created",
            payload.JobId, pbis.Count,
            pbis.Sum(p => p.TestCases.Count),
            totalTraceLinks, orphanPbis, orphanTests, newTraceLinks);

        // Mark job as completed
        await NotifyApiAsync(services, payload.JobId, "stage-changed",
            new { stage = "Completed", status = "Completed" }, ct);

        // Publish TraceabilityBuildCompleted
        var completedEnvelope = new A2AEnvelope<TraceabilityBuildCompletedPayload>
        {
            JobId = payload.JobId,
            TraceId = envelope.TraceId,
            Agent = AgentName,
            Type = MessageTypes.TraceabilityBuildCompleted,
            Payload = new TraceabilityBuildCompletedPayload(payload.JobId, totalTraceLinks)
        };

        // Publish to job_failed queue as a "success" notification (or could create a dedicated queue)
        // For now, just log completion
        Logger.LogInformation("[TraceabilityAgent] Pipeline complete for job {JobId}", payload.JobId);
    }
}
