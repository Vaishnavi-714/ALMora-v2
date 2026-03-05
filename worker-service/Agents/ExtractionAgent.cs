using System.Text.Json;
using ALMora.Shared.Contracts;
using ALMora.Shared.Infrastructure;
using ALMora.Worker.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using UglyToad.PdfPig;
using MsgReader.Outlook;

namespace ALMora.Worker.Agents;

/// <summary>
/// Agent 2: Extraction Agent
/// Extracts raw text from uploaded files (PDF, MSG, TXT).
/// PDFs capture page numbers. Stores extracted artifact as JSON in MinIO.
/// </summary>
public class ExtractionAgent : AgentConsumerBase<ExtractionRequestedPayload>
{
    protected override string QueueName => QueueNames.Extraction;
    protected override string AgentName => "ExtractionAgent";

    public ExtractionAgent(IServiceScopeFactory scopeFactory, IOptions<RabbitMqSettings> rabbitSettings, ILogger<ExtractionAgent> logger)
        : base(scopeFactory, rabbitSettings, logger) { }

    protected override async Task ProcessMessageAsync(A2AEnvelope<ExtractionRequestedPayload> envelope, IServiceProvider services, CancellationToken ct)
    {
        var minio = services.GetRequiredService<IMinioStorageService>();
        var publisher = services.GetRequiredService<IMessagePublisher>();
        var payload = envelope.Payload;

        Logger.LogInformation("[ExtractionAgent] Extracting source {SourceId} ({FileType}) for job {JobId}",
            payload.SourceId, payload.FileType, payload.JobId);

        // Download file from MinIO
        using var fileStream = await minio.DownloadFileAsync(payload.StoragePath, ct);
        using var memStream = new MemoryStream();
        await fileStream.CopyToAsync(memStream, ct);
        memStream.Position = 0;

        // Extract pages based on file type
        List<PageText> pages;

        switch (payload.FileType.ToUpperInvariant())
        {
            case "PDF":
                pages = ExtractPdf(memStream);
                break;
            case "MSG":
                pages = ExtractMsg(memStream);
                break;
            case "TXT":
            case "PASTED_TEXT":
            case "TRANSCRIPT":
                pages = ExtractText(memStream);
                break;
            default:
                throw new InvalidOperationException($"Unsupported file type: {payload.FileType}");
        }

        Logger.LogInformation("[ExtractionAgent] Extracted {PageCount} pages from {FileName}", pages.Count, payload.FileName);

        // Store extracted artifact as JSON in MinIO
        var artifactKey = $"jobs/{payload.JobId}/extracted/{payload.SourceId}.json";
        var artifactJson = JsonSerializer.Serialize(new
        {
            sourceId = payload.SourceId,
            pages = pages
        }, new JsonSerializerOptions { WriteIndented = true });

        await minio.UploadJsonAsync(artifactKey, artifactJson, ct);

        // Notify API of source processed
        await NotifyApiAsync(services, payload.JobId, "source-processed",
            new { sourceId = payload.SourceId, status = "Extracted", pageCount = pages.Count }, ct);

        // Publish ExtractionCompleted -> chunking_embedding queue
        var completedEnvelope = new A2AEnvelope<ExtractionCompletedPayload>
        {
            JobId = payload.JobId,
            TraceId = envelope.TraceId,
            Agent = AgentName,
            Type = MessageTypes.ExtractionCompleted,
            Payload = new ExtractionCompletedPayload(
                payload.JobId, payload.SourceId, artifactKey, pages)
        };

        await publisher.PublishAsync(QueueNames.ChunkingEmbedding, completedEnvelope, ct);
    }

    private List<PageText> ExtractPdf(MemoryStream stream)
    {
        var pages = new List<PageText>();
        using var document = PdfDocument.Open(stream);

        foreach (var page in document.GetPages())
        {
            var text = page.Text;
            if (!string.IsNullOrWhiteSpace(text))
            {
                pages.Add(new PageText(page.Number, text));
            }
        }

        return pages;
    }

    private List<PageText> ExtractMsg(MemoryStream stream)
    {
        var pages = new List<PageText>();

        using var msg = new Storage.Message(stream);
        var parts = new List<string>();

        if (!string.IsNullOrWhiteSpace(msg.Subject))
            parts.Add($"Subject: {msg.Subject}");

        if (!string.IsNullOrWhiteSpace(msg.BodyText))
            parts.Add(msg.BodyText);
        else if (!string.IsNullOrWhiteSpace(msg.BodyHtml))
            parts.Add(msg.BodyHtml); // Fallback to HTML body

        var fullText = string.Join("\n\n", parts);
        if (!string.IsNullOrWhiteSpace(fullText))
        {
            pages.Add(new PageText(1, fullText));
        }

        return pages;
    }

    private List<PageText> ExtractText(MemoryStream stream)
    {
        stream.Position = 0;
        using var reader = new StreamReader(stream);
        var text = reader.ReadToEnd();

        var pages = new List<PageText>();
        if (!string.IsNullOrWhiteSpace(text))
        {
            pages.Add(new PageText(1, text));
        }
        return pages;
    }
}
