using ALMora.Shared.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ALMora.Api.Controllers;

[ApiController]
[Route("")]
public class BacklogController : ControllerBase
{
    private readonly AlMoraDbContext _db;

    public BacklogController(AlMoraDbContext db)
    {
        _db = db;
    }

    /// <summary>Get all PBIs for a job</summary>
    [HttpGet("jobs/{jobId:guid}/pbis")]
    public async Task<IActionResult> GetPbis(Guid jobId, CancellationToken ct)
    {
        var pbis = await _db.Pbis
            .Where(p => p.JobId == jobId)
            .AsNoTracking()
            .OrderBy(p => p.CreatedAt)
            .Select(p => new
            {
                p.PbiId,
                p.Title,
                p.Description,
                p.AcceptanceCriteriaJson,
                Priority = p.Priority.ToString(),
                Size = p.Size.ToString(),
                p.DependenciesJson,
                p.ConfidenceScore,
                Status = p.Status.ToString(),
                p.CreatedAt
            })
            .ToListAsync(ct);

        return Ok(pbis);
    }

    /// <summary>Get a specific PBI by ID</summary>
    [HttpGet("pbis/{pbiId:guid}")]
    public async Task<IActionResult> GetPbi(Guid pbiId, CancellationToken ct)
    {
        var pbi = await _db.Pbis
            .Include(p => p.TraceLinks)
            .Include(p => p.TestCases)
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.PbiId == pbiId, ct);

        if (pbi == null) return NotFound(new { error = $"PBI {pbiId} not found" });

        return Ok(new
        {
            pbi.PbiId,
            pbi.Title,
            pbi.Description,
            pbi.AcceptanceCriteriaJson,
            Priority = pbi.Priority.ToString(),
            Size = pbi.Size.ToString(),
            pbi.DependenciesJson,
            pbi.ConfidenceScore,
            Status = pbi.Status.ToString(),
            pbi.CreatedAt,
            traceLinks = pbi.TraceLinks.Select(tl => new
            {
                tl.TraceId,
                tl.ChunkId,
                tl.SourceId,
                tl.PageIndex,
                tl.EvidenceSnippet
            }),
            testCount = pbi.TestCases.Count
        });
    }
}
