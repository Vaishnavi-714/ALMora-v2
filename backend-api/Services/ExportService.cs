using ALMora.Shared.Data;
using ALMora.Shared.Data.Entities;
using CsvHelper;
using CsvHelper.Configuration;
using Microsoft.EntityFrameworkCore;
using System.Globalization;
using System.Text.Json;

namespace ALMora.Api.Services;

public interface IExportService
{
    Task<byte[]> ExportBacklogCsvAsync(Guid jobId, CancellationToken ct = default);
    Task<byte[]> ExportTestsCsvAsync(Guid jobId, CancellationToken ct = default);
    Task<string> ExportTraceabilityJsonAsync(Guid jobId, CancellationToken ct = default);
}

public class ExportService : IExportService
{
    private readonly AlMoraDbContext _db;

    public ExportService(AlMoraDbContext db)
    {
        _db = db;
    }

    public async Task<byte[]> ExportBacklogCsvAsync(Guid jobId, CancellationToken ct = default)
    {
        var pbis = await _db.Pbis
            .Where(p => p.JobId == jobId)
            .AsNoTracking()
            .OrderBy(p => p.CreatedAt)
            .ToListAsync(ct);

        using var ms = new MemoryStream();
        using var writer = new StreamWriter(ms);
        using var csv = new CsvWriter(writer, new CsvConfiguration(CultureInfo.InvariantCulture));

        csv.WriteField("PbiId");
        csv.WriteField("Title");
        csv.WriteField("Description");
        csv.WriteField("AcceptanceCriteria");
        csv.WriteField("Priority");
        csv.WriteField("Size");
        csv.WriteField("Dependencies");
        csv.WriteField("ConfidenceScore");
        csv.WriteField("Status");
        csv.WriteField("CreatedAt");
        await csv.NextRecordAsync();

        foreach (var pbi in pbis)
        {
            csv.WriteField(pbi.PbiId);
            csv.WriteField(pbi.Title);
            csv.WriteField(pbi.Description);
            csv.WriteField(pbi.AcceptanceCriteriaJson);
            csv.WriteField(pbi.Priority.ToString());
            csv.WriteField(pbi.Size.ToString());
            csv.WriteField(pbi.DependenciesJson);
            csv.WriteField(pbi.ConfidenceScore);
            csv.WriteField(pbi.Status.ToString());
            csv.WriteField(pbi.CreatedAt.ToString("o"));
            await csv.NextRecordAsync();
        }

        await writer.FlushAsync(ct);
        return ms.ToArray();
    }

    public async Task<byte[]> ExportTestsCsvAsync(Guid jobId, CancellationToken ct = default)
    {
        var tests = await _db.TestCases
            .Where(t => t.Pbi.JobId == jobId)
            .Include(t => t.Pbi)
            .AsNoTracking()
            .OrderBy(t => t.CreatedAt)
            .ToListAsync(ct);

        using var ms = new MemoryStream();
        using var writer = new StreamWriter(ms);
        using var csv = new CsvWriter(writer, new CsvConfiguration(CultureInfo.InvariantCulture));

        csv.WriteField("TestId");
        csv.WriteField("PbiId");
        csv.WriteField("PbiTitle");
        csv.WriteField("Title");
        csv.WriteField("Steps");
        csv.WriteField("Expected");
        csv.WriteField("Type");
        csv.WriteField("Status");
        csv.WriteField("CreatedAt");
        await csv.NextRecordAsync();

        foreach (var test in tests)
        {
            csv.WriteField(test.TestId);
            csv.WriteField(test.PbiId);
            csv.WriteField(test.Pbi.Title);
            csv.WriteField(test.Title);
            csv.WriteField(test.StepsJson);
            csv.WriteField(test.ExpectedJson);
            csv.WriteField(test.Type.ToString());
            csv.WriteField(test.Status.ToString());
            csv.WriteField(test.CreatedAt.ToString("o"));
            await csv.NextRecordAsync();
        }

        await writer.FlushAsync(ct);
        return ms.ToArray();
    }

    public async Task<string> ExportTraceabilityJsonAsync(Guid jobId, CancellationToken ct = default)
    {
        var traceLinks = await _db.TraceLinks
            .Where(t => t.Pbi.JobId == jobId)
            .Include(t => t.Pbi)
            .Include(t => t.Chunk)
                .ThenInclude(c => c.Source)
            .AsNoTracking()
            .ToListAsync(ct);

        var graph = new
        {
            jobId = jobId,
            exportedAt = DateTime.UtcNow,
            totalLinks = traceLinks.Count,
            links = traceLinks.Select(tl => new
            {
                traceId = tl.TraceId,
                pbi = new { tl.PbiId, tl.Pbi.Title },
                source = new { tl.SourceId, tl.Chunk.Source.FileName },
                chunk = new { tl.ChunkId, ChunkPreview = tl.Chunk.ChunkText[..Math.Min(200, tl.Chunk.ChunkText.Length)] },
                pageIndex = tl.PageIndex,
                evidenceSnippet = tl.EvidenceSnippet
            })
        };

        return JsonSerializer.Serialize(graph, new JsonSerializerOptions { WriteIndented = true });
    }
}
