using ALMora.Shared.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ALMora.Api.Controllers;

[ApiController]
[Route("pbis/{pbiId:guid}/tests")]
public class TestsController : ControllerBase
{
    private readonly AlMoraDbContext _db;

    public TestsController(AlMoraDbContext db)
    {
        _db = db;
    }

    /// <summary>Get all test cases for a PBI</summary>
    [HttpGet]
    public async Task<IActionResult> GetTests(Guid pbiId, CancellationToken ct)
    {
        var tests = await _db.TestCases
            .Where(t => t.PbiId == pbiId)
            .AsNoTracking()
            .OrderBy(t => t.CreatedAt)
            .Select(t => new
            {
                t.TestId,
                t.PbiId,
                t.Title,
                t.StepsJson,
                t.ExpectedJson,
                Type = t.Type.ToString(),
                Status = t.Status.ToString(),
                t.CreatedAt
            })
            .ToListAsync(ct);

        return Ok(tests);
    }
}
