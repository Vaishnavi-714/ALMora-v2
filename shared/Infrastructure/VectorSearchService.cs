using ALMora.Shared.Contracts;
using ALMora.Shared.Data;
using ALMora.Shared.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Pgvector;

namespace ALMora.Shared.Infrastructure;

public interface IVectorSearchService
{
    Task<List<ExtractedChunk>> SearchSimilarChunksAsync(Guid jobId, float[] queryEmbedding, int topK, CancellationToken ct = default);
    Task<List<ExtractedChunk>> SearchSimilarChunksForSourceAsync(Guid jobId, Guid sourceId, float[] queryEmbedding, int topK, CancellationToken ct = default);
}

public class VectorSearchService : IVectorSearchService
{
    private readonly AlMoraDbContext _db;
    private readonly VectorSearchSettings _settings;
    private readonly ILogger<VectorSearchService> _logger;

    public VectorSearchService(AlMoraDbContext db, IOptions<VectorSearchSettings> settings, ILogger<VectorSearchService> logger)
    {
        _db = db;
        _settings = settings.Value;
        _logger = logger;
    }

    public async Task<List<ExtractedChunk>> SearchSimilarChunksAsync(
        Guid jobId, float[] queryEmbedding, int topK, CancellationToken ct = default)
    {
        var queryVector = new Vector(queryEmbedding);
        var k = topK > 0 ? topK : _settings.TopK;

        _logger.LogDebug("Searching top {K} chunks for job {JobId}", k, jobId);

        // Use raw SQL for pgvector cosine distance operator
        var chunks = await _db.ExtractedChunks
            .FromSqlInterpolated($@"
                SELECT * FROM extracted_chunks 
                WHERE job_id = {jobId} 
                  AND embedding IS NOT NULL
                ORDER BY embedding <=> {queryVector}::vector 
                LIMIT {k}")
            .AsNoTracking()
            .ToListAsync(ct);

        _logger.LogDebug("Found {Count} similar chunks", chunks.Count);
        return chunks;
    }

    public async Task<List<ExtractedChunk>> SearchSimilarChunksForSourceAsync(
        Guid jobId, Guid sourceId, float[] queryEmbedding, int topK, CancellationToken ct = default)
    {
        var queryVector = new Vector(queryEmbedding);
        var k = topK > 0 ? topK : _settings.TopK;

        var chunks = await _db.ExtractedChunks
            .FromSqlInterpolated($@"
                SELECT * FROM extracted_chunks 
                WHERE job_id = {jobId} 
                  AND source_id = {sourceId}
                  AND embedding IS NOT NULL
                ORDER BY embedding <=> {queryVector}::vector 
                LIMIT {k}")
            .AsNoTracking()
            .ToListAsync(ct);

        return chunks;
    }
}
