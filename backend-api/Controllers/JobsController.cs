using ALMora.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace ALMora.Api.Controllers;

[ApiController]
[Route("jobs")]
public class JobsController : ControllerBase
{
    private readonly IJobService _jobService;
    private readonly ILogger<JobsController> _logger;

    public JobsController(IJobService jobService, ILogger<JobsController> logger)
    {
        _jobService = jobService;
        _logger = logger;
    }

    /// <summary>Creates a new job</summary>
    [HttpPost]
    public async Task<IActionResult> CreateJob(CancellationToken ct)
    {
        var job = await _jobService.CreateJobAsync(ct);
        return Ok(new { jobId = job.JobId, status = job.Status.ToString(), stage = job.Stage.ToString() });
    }

    /// <summary>Gets job status and details</summary>
    [HttpGet("{jobId:guid}")]
    public async Task<IActionResult> GetJob(Guid jobId, CancellationToken ct)
    {
        var job = await _jobService.GetJobAsync(jobId, ct);
        if (job == null) return NotFound(new { error = $"Job {jobId} not found" });

        return Ok(new
        {
            jobId = job.JobId,
            status = job.Status.ToString(),
            stage = job.Stage.ToString(),
            createdAt = job.CreatedAt,
            completedAt = job.CompletedAt,
            error = job.Error,
            sourceCount = job.Sources.Count
        });
    }

    /// <summary>Finalizes job and starts the processing pipeline</summary>
    [HttpPost("{jobId:guid}/finalize")]
    public async Task<IActionResult> FinalizeJob(Guid jobId, CancellationToken ct)
    {
        try
        {
            var job = await _jobService.FinalizeJobAsync(jobId, ct);
            return Ok(new { jobId = job.JobId, status = job.Status.ToString(), message = "Pipeline started" });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }
}
