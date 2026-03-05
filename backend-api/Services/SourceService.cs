using ALMora.Shared.Contracts;
using ALMora.Shared.Data;
using ALMora.Shared.Data.Entities;
using ALMora.Shared.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ALMora.Api.Services;

public interface ISourceService
{
    Task<JobSource> UploadSourceAsync(Guid jobId, IFormFile file, CancellationToken ct = default);
    Task<JobSource> PasteSourceAsync(Guid jobId, string text, string type, string? fileName, CancellationToken ct = default);
    Task<List<JobSource>> GetSourcesAsync(Guid jobId, CancellationToken ct = default);
}

public class SourceService : ISourceService
{
    private readonly AlMoraDbContext _db;
    private readonly IMinioStorageService _minio;
    private readonly ApiSettings _apiSettings;
    private readonly ILogger<SourceService> _logger;

    public SourceService(AlMoraDbContext db, IMinioStorageService minio, IOptions<ApiSettings> apiSettings, ILogger<SourceService> logger)
    {
        _db = db;
        _minio = minio;
        _apiSettings = apiSettings.Value;
        _logger = logger;
    }

    public async Task<JobSource> UploadSourceAsync(Guid jobId, IFormFile file, CancellationToken ct = default)
    {
        var job = await _db.Jobs.Include(j => j.Sources).FirstOrDefaultAsync(j => j.JobId == jobId, ct)
            ?? throw new InvalidOperationException($"Job {jobId} not found");

        if (job.Sources.Count >= _apiSettings.MaxSourcesPerJob)
            throw new InvalidOperationException($"Maximum {_apiSettings.MaxSourcesPerJob} sources per job");

        if (file.Length > _apiSettings.MaxFileSizeBytes)
            throw new InvalidOperationException($"File exceeds maximum size of {_apiSettings.MaxFileSizeBytes} bytes");

        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!_apiSettings.AllowedFileExtensions.Contains(ext))
            throw new InvalidOperationException($"File type {ext} not supported. Allowed: {string.Join(", ", _apiSettings.AllowedFileExtensions)}");

        var fileType = ext switch
        {
            ".pdf" => FileType.PDF,
            ".msg" => FileType.MSG,
            ".txt" => FileType.TXT,
            _ => throw new InvalidOperationException($"Unsupported file extension: {ext}")
        };

        var sourceId = Guid.NewGuid();
        var storagePath = $"jobs/{jobId}/sources/{sourceId}/{file.FileName}";

        using var stream = file.OpenReadStream();
        await _minio.UploadFileAsync(storagePath, stream, file.ContentType ?? "application/octet-stream", ct);

        var source = new JobSource
        {
            SourceId = sourceId,
            JobId = jobId,
            FileName = file.FileName,
            FileType = fileType,
            StoragePath = storagePath
        };

        _db.JobSources.Add(source);
        await _db.SaveChangesAsync(ct);

        _logger.LogInformation("Uploaded source {SourceId} ({FileName}) for job {JobId}", sourceId, file.FileName, jobId);
        return source;
    }

    public async Task<JobSource> PasteSourceAsync(Guid jobId, string text, string type, string? fileName, CancellationToken ct = default)
    {
        var job = await _db.Jobs.Include(j => j.Sources).FirstOrDefaultAsync(j => j.JobId == jobId, ct)
            ?? throw new InvalidOperationException($"Job {jobId} not found");

        if (job.Sources.Count >= _apiSettings.MaxSourcesPerJob)
            throw new InvalidOperationException($"Maximum {_apiSettings.MaxSourcesPerJob} sources per job");

        var fileType = type.ToUpperInvariant() switch
        {
            "PASTED_TEXT" => FileType.PASTED_TEXT,
            "TRANSCRIPT" => FileType.TRANSCRIPT,
            _ => FileType.PASTED_TEXT
        };

        var sourceId = Guid.NewGuid();
        var name = fileName ?? $"{type.ToLower()}_{sourceId:N}.txt";
        var storagePath = $"jobs/{jobId}/sources/{sourceId}/{name}";

        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(text));
        await _minio.UploadFileAsync(storagePath, stream, "text/plain", ct);

        var source = new JobSource
        {
            SourceId = sourceId,
            JobId = jobId,
            FileName = name,
            FileType = fileType,
            StoragePath = storagePath
        };

        _db.JobSources.Add(source);
        await _db.SaveChangesAsync(ct);

        _logger.LogInformation("Pasted source {SourceId} ({FileType}) for job {JobId}", sourceId, fileType, jobId);
        return source;
    }

    public async Task<List<JobSource>> GetSourcesAsync(Guid jobId, CancellationToken ct = default)
    {
        return await _db.JobSources
            .Where(s => s.JobId == jobId)
            .AsNoTracking()
            .OrderBy(s => s.UploadedAt)
            .ToListAsync(ct);
    }
}
