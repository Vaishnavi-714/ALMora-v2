using ALMora.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace ALMora.Api.Controllers;

[ApiController]
[Route("jobs/{jobId:guid}/export")]
public class ExportController : ControllerBase
{
    private readonly IExportService _exportService;

    public ExportController(IExportService exportService)
    {
        _exportService = exportService;
    }

    /// <summary>Export backlog as CSV</summary>
    [HttpGet("backlog.csv")]
    public async Task<IActionResult> ExportBacklogCsv(Guid jobId, CancellationToken ct)
    {
        var csv = await _exportService.ExportBacklogCsvAsync(jobId, ct);
        return File(csv, "text/csv", $"backlog_{jobId}.csv");
    }

    /// <summary>Export test cases as CSV</summary>
    [HttpGet("tests.csv")]
    public async Task<IActionResult> ExportTestsCsv(Guid jobId, CancellationToken ct)
    {
        var csv = await _exportService.ExportTestsCsvAsync(jobId, ct);
        return File(csv, "text/csv", $"tests_{jobId}.csv");
    }

    /// <summary>Export traceability as JSON</summary>
    [HttpGet("traceability.json")]
    public async Task<IActionResult> ExportTraceabilityJson(Guid jobId, CancellationToken ct)
    {
        var json = await _exportService.ExportTraceabilityJsonAsync(jobId, ct);
        return Content(json, "application/json");
    }
}
