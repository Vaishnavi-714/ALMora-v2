using ALMora.Shared.Contracts;
using ALMora.Shared.Data;
using ALMora.Shared.Data.Entities;
using ALMora.Shared.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ALMora.Api.Services;

public interface IJobService
{
    Task<Job> CreateJobAsync(CancellationToken ct = default);
    Task<Job?> GetJobAsync(Guid jobId, CancellationToken ct = default);
    Task<Job> FinalizeJobAsync(Guid jobId, CancellationToken ct = default);
    Task UpdateJobStatusAsync(Guid jobId, JobStatus status, JobStage stage, string? error = null, CancellationToken ct = default);
}

public class JobService : IJobService
{
    private readonly AlMoraDbContext _db;
    private readonly IMessagePublisher _publisher;
    private readonly ILogger<JobService> _logger;

    public JobService(AlMoraDbContext db, IMessagePublisher publisher, ILogger<JobService> logger)
    {
        _db = db;
        _publisher = publisher;
        _logger = logger;
    }

    public async Task<Job> CreateJobAsync(CancellationToken ct = default)
    {
        var job = new Job
        {
            Status = JobStatus.WaitingForFiles,
            Stage = JobStage.Uploading
        };

        _db.Jobs.Add(job);
        await _db.SaveChangesAsync(ct);

        _logger.LogInformation("Created job {JobId}", job.JobId);
        return job;
    }

    public async Task<Job?> GetJobAsync(Guid jobId, CancellationToken ct = default)
    {
        return await _db.Jobs
            .Include(j => j.Sources)
            .AsNoTracking()
            .FirstOrDefaultAsync(j => j.JobId == jobId, ct);
    }

    public async Task<Job> FinalizeJobAsync(Guid jobId, CancellationToken ct = default)
    {
        var job = await _db.Jobs
            .Include(j => j.Sources)
            .FirstOrDefaultAsync(j => j.JobId == jobId, ct)
            ?? throw new InvalidOperationException($"Job {jobId} not found");

        if (job.Sources.Count == 0)
            throw new InvalidOperationException("Job has no sources uploaded");

        job.Status = JobStatus.Queued;
        job.Stage = JobStage.Extracting;
        await _db.SaveChangesAsync(ct);

        // Publish SourcesUploaded to ingestion queue
        var sources = job.Sources.Select(s => new SourceInfo(
            s.SourceId, s.FileName, s.FileType.ToString(), s.StoragePath
        )).ToList();

        var envelope = new A2AEnvelope<SourcesUploadedPayload>
        {
            JobId = jobId,
            TraceId = Guid.NewGuid().ToString(),
            Agent = "api",
            Type = MessageTypes.SourcesUploaded,
            Payload = new SourcesUploadedPayload(jobId, sources)
        };

        await _publisher.PublishAsync(QueueNames.Ingestion, envelope, ct);

        _logger.LogInformation("Job {JobId} finalized and queued with {Count} sources", jobId, sources.Count);
        return job;
    }

    public async Task UpdateJobStatusAsync(Guid jobId, JobStatus status, JobStage stage, string? error = null, CancellationToken ct = default)
    {
        var job = await _db.Jobs.FindAsync(new object[] { jobId }, ct)
            ?? throw new InvalidOperationException($"Job {jobId} not found");

        job.Status = status;
        job.Stage = stage;
        job.Error = error;

        if (status == JobStatus.Completed || status == JobStatus.Failed)
            job.CompletedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);
        _logger.LogInformation("Updated job {JobId} to status={Status}, stage={Stage}", jobId, status, stage);
    }
}
