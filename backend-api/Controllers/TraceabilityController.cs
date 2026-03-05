using ALMora.Shared.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ALMora.Api.Controllers;

[ApiController]
[Route("jobs/{jobId:guid}/traceability")]
public class TraceabilityController : ControllerBase
{
    private readonly AlMoraDbContext _db;

    public TraceabilityController(AlMoraDbContext db)
    {
        _db = db;
    }

    /// <summary>Get traceability graph for a job</summary>
    [HttpGet]
    public async Task<IActionResult> GetTraceability(Guid jobId, CancellationToken ct)
    {
        var job = await _db.Jobs
            .AsNoTracking()
            .FirstOrDefaultAsync(j => j.JobId == jobId, ct);

        if (job == null) return NotFound(new { error = $"Job {jobId} not found" });

        var sources = await _db.JobSources
            .Where(s => s.JobId == jobId)
            .AsNoTracking()
            .Select(s => new { s.SourceId, s.FileName, s.FileType })
            .ToListAsync(ct);

        var chunks = await _db.ExtractedChunks
            .Where(c => c.JobId == jobId)
            .AsNoTracking()
            .Select(c => new { c.ChunkId, c.SourceId, c.PageIndex, c.ChunkText })
            .ToListAsync(ct);

        var chunkResults = chunks.Select(c => new {
            c.ChunkId, c.SourceId, c.PageIndex,
            ChunkPreview = c.ChunkText.Length > 100 ? c.ChunkText[..100] : c.ChunkText
        }).ToList();

        var pbis = await _db.Pbis
            .Where(p => p.JobId == jobId)
            .AsNoTracking()
            .ToListAsync(ct);

        var pbiResults = pbis.Select(p => new {
            p.PbiId, p.Title, Priority = p.Priority.ToString(), Status = p.Status.ToString()
        }).ToList();

        var tests = await _db.TestCases
            .Where(t => t.Pbi.JobId == jobId)
            .AsNoTracking()
            .ToListAsync(ct);

        var testResults = tests.Select(t => new {
            t.TestId, t.PbiId, t.Title, Type = t.Type.ToString()
        }).ToList();

        var traceLinks = await _db.TraceLinks
            .Where(tl => tl.Pbi.JobId == jobId)
            .AsNoTracking()
            .Select(tl => new { tl.TraceId, tl.PbiId, tl.ChunkId, tl.SourceId, tl.PageIndex, tl.EvidenceSnippet })
            .ToListAsync(ct);

        return Ok(new
        {
            jobId,
            status = job.Status.ToString(),
            stage = job.Stage.ToString(),
            nodes = new { sources, chunks = chunkResults, pbis = pbiResults, tests = testResults },
            edges = traceLinks
        });
    }
}
