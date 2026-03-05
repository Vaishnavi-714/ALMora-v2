using ALMora.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace ALMora.Api.Controllers;

[ApiController]
[Route("jobs/{jobId:guid}/sources")]
public class SourcesController : ControllerBase
{
    private readonly ISourceService _sourceService;
    private readonly ILogger<SourcesController> _logger;

    public SourcesController(ISourceService sourceService, ILogger<SourcesController> logger)
    {
        _sourceService = sourceService;
        _logger = logger;
    }

    /// <summary>Upload a file source (multipart)</summary>
    [HttpPost("upload")]
    [RequestSizeLimit(52_428_800)]
    public async Task<IActionResult> UploadSource(Guid jobId, IFormFile file, CancellationToken ct)
    {
        try
        {
            var source = await _sourceService.UploadSourceAsync(jobId, file, ct);
            return Ok(new
            {
                sourceId = source.SourceId,
                fileName = source.FileName,
                fileType = source.FileType.ToString(),
                storagePath = source.StoragePath
            });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    /// <summary>Paste text or transcript as a source</summary>
    [HttpPost("paste")]
    public async Task<IActionResult> PasteSource(Guid jobId, [FromBody] PasteSourceRequest request, CancellationToken ct)
    {
        try
        {
            var source = await _sourceService.PasteSourceAsync(jobId, request.Text, request.Type, request.FileNameOptional, ct);
            return Ok(new
            {
                sourceId = source.SourceId,
                fileName = source.FileName,
                fileType = source.FileType.ToString(),
                storagePath = source.StoragePath
            });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    /// <summary>List all sources for a job</summary>
    [HttpGet]
    public async Task<IActionResult> GetSources(Guid jobId, CancellationToken ct)
    {
        var sources = await _sourceService.GetSourcesAsync(jobId, ct);
        return Ok(sources.Select(s => new
        {
            sourceId = s.SourceId,
            fileName = s.FileName,
            fileType = s.FileType.ToString(),
            storagePath = s.StoragePath,
            uploadedAt = s.UploadedAt
        }));
    }
}

public record PasteSourceRequest(string Text, string Type, string? FileNameOptional = null);
