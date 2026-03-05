using Amazon.S3;
using Amazon.S3.Model;
using ALMora.Shared.Contracts;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ALMora.Shared.Infrastructure;

public interface IMinioStorageService
{
    Task EnsureBucketExistsAsync(CancellationToken ct = default);
    Task<string> UploadFileAsync(string key, Stream stream, string contentType, CancellationToken ct = default);
    Task<Stream> DownloadFileAsync(string key, CancellationToken ct = default);
    Task<string> UploadJsonAsync(string key, string json, CancellationToken ct = default);
    Task<string> DownloadJsonAsync(string key, CancellationToken ct = default);
}

public class MinioStorageService : IMinioStorageService
{
    private readonly IAmazonS3 _s3;
    private readonly MinioSettings _settings;
    private readonly ILogger<MinioStorageService> _logger;

    public MinioStorageService(IAmazonS3 s3, IOptions<MinioSettings> settings, ILogger<MinioStorageService> logger)
    {
        _s3 = s3;
        _settings = settings.Value;
        _logger = logger;
    }

    public async Task EnsureBucketExistsAsync(CancellationToken ct = default)
    {
        try
        {
            await _s3.PutBucketAsync(new PutBucketRequest { BucketName = _settings.BucketName }, ct);
            _logger.LogInformation("Bucket {Bucket} ensured", _settings.BucketName);
        }
        catch (AmazonS3Exception ex) when (ex.ErrorCode == "BucketAlreadyOwnedByYou" || ex.ErrorCode == "BucketAlreadyExists")
        {
            _logger.LogDebug("Bucket {Bucket} already exists", _settings.BucketName);
        }
    }

    public async Task<string> UploadFileAsync(string key, Stream stream, string contentType, CancellationToken ct = default)
    {
        var request = new PutObjectRequest
        {
            BucketName = _settings.BucketName,
            Key = key,
            InputStream = stream,
            ContentType = contentType
        };

        await _s3.PutObjectAsync(request, ct);
        _logger.LogInformation("Uploaded file to {Key}", key);
        return key;
    }

    public async Task<Stream> DownloadFileAsync(string key, CancellationToken ct = default)
    {
        var response = await _s3.GetObjectAsync(_settings.BucketName, key, ct);
        _logger.LogInformation("Downloaded file from {Key}", key);
        return response.ResponseStream;
    }

    public async Task<string> UploadJsonAsync(string key, string json, CancellationToken ct = default)
    {
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json));
        return await UploadFileAsync(key, stream, "application/json", ct);
    }

    public async Task<string> DownloadJsonAsync(string key, CancellationToken ct = default)
    {
        using var stream = await DownloadFileAsync(key, ct);
        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync(ct);
    }
}
