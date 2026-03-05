using ALMora.Api.Hubs;
using ALMora.Api.Services;
using ALMora.Shared.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;

namespace ALMora.Api.InternalControllers;

/// <summary>
/// Internal endpoints called by the worker service to broadcast SignalR events
/// and update job status. Not exposed publicly.
/// </summary>
[ApiController]
[Route("internal/jobs/{jobId:guid}/events")]
public class InternalEventsController : ControllerBase
{
    private readonly IHubContext<JobsHub> _hubContext;
    private readonly IJobService _jobService;
    private readonly ILogger<InternalEventsController> _logger;

    public InternalEventsController(IHubContext<JobsHub> hubContext, IJobService jobService, ILogger<InternalEventsController> logger)
    {
        _hubContext = hubContext;
        _jobService = jobService;
        _logger = logger;
    }

    [HttpPost("stage-changed")]
    public async Task<IActionResult> StageChanged(Guid jobId, [FromBody] StageChangedRequest request, CancellationToken ct)
    {
        // Parse enums
        if (Enum.TryParse<JobStatus>(request.Status, true, out var status) &&
            Enum.TryParse<JobStage>(request.Stage, true, out var stage))
        {
            await _jobService.UpdateJobStatusAsync(jobId, status, stage, request.Error, ct);
        }

        await _hubContext.Clients.Group(jobId.ToString())
            .SendAsync("JobStageChanged", new JobStageChangedEvent(jobId, request.Stage, request.Status), ct);

        _logger.LogInformation("Broadcast JobStageChanged for {JobId}: {Stage}/{Status}", jobId, request.Stage, request.Status);
        return Ok();
    }

    [HttpPost("source-processed")]
    public async Task<IActionResult> SourceProcessed(Guid jobId, [FromBody] SourceProcessedRequest request, CancellationToken ct)
    {
        await _hubContext.Clients.Group(jobId.ToString())
            .SendAsync("SourceProcessed", new SourceProcessedEvent(jobId, request.SourceId, request.Status, request.PageCount), ct);

        return Ok();
    }

    [HttpPost("backlog-ready")]
    public async Task<IActionResult> BacklogReady(Guid jobId, [FromBody] BacklogReadyRequest request, CancellationToken ct)
    {
        await _hubContext.Clients.Group(jobId.ToString())
            .SendAsync("BacklogReady", new BacklogReadyEvent(jobId, request.PbiCount), ct);

        return Ok();
    }

    [HttpPost("tests-ready")]
    public async Task<IActionResult> TestsReady(Guid jobId, [FromBody] TestsReadyRequest request, CancellationToken ct)
    {
        await _hubContext.Clients.Group(jobId.ToString())
            .SendAsync("TestsReady", new TestsReadyEvent(jobId, request.TestCount), ct);

        return Ok();
    }

    [HttpPost("job-failed")]
    public async Task<IActionResult> JobFailed(Guid jobId, [FromBody] JobFailedRequest request, CancellationToken ct)
    {
        await _jobService.UpdateJobStatusAsync(jobId, JobStatus.Failed, JobStage.Uploading, request.Error, ct);

        await _hubContext.Clients.Group(jobId.ToString())
            .SendAsync("JobFailed", new JobFailedEvent(jobId, request.Error), ct);

        return Ok();
    }
}

public record StageChangedRequest(string Stage, string Status, string? Error = null);
public record SourceProcessedRequest(Guid SourceId, string Status, int PageCount);
public record BacklogReadyRequest(int PbiCount);
public record TestsReadyRequest(int TestCount);
public record JobFailedRequest(string Error);
