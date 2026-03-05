using System.Text.Json.Serialization;

namespace ALMora.Shared.Contracts;

// ─── Queue Names ─────────────────────────────────────────────────────
public static class QueueNames
{
    public const string Ingestion = "a2a.ingestion";
    public const string Extraction = "a2a.extraction";
    public const string ChunkingEmbedding = "a2a.chunking_embedding";
    public const string Cleaning = "a2a.cleaning";
    public const string Backlog = "a2a.backlog";
    public const string Tests = "a2a.tests";
    public const string Traceability = "a2a.traceability";
    public const string JobFailed = "a2a.job_failed";

    public static string Dlq(string queue) => $"{queue}.dlq";
}

// ─── Message Type Constants ──────────────────────────────────────────
public static class MessageTypes
{
    public const string JobCreated = "JobCreated";
    public const string SourcesUploaded = "SourcesUploaded";
    public const string ExtractionRequested = "ExtractionRequested";
    public const string ExtractionCompleted = "ExtractionCompleted";
    public const string ChunkingEmbeddingRequested = "ChunkingEmbeddingRequested";
    public const string ChunkingEmbeddingCompleted = "ChunkingEmbeddingCompleted";
    public const string CleaningRequested = "CleaningRequested";
    public const string CleaningCompleted = "CleaningCompleted";
    public const string BacklogGenerationRequested = "BacklogGenerationRequested";
    public const string BacklogGenerationCompleted = "BacklogGenerationCompleted";
    public const string TestGenerationRequested = "TestGenerationRequested";
    public const string TestGenerationCompleted = "TestGenerationCompleted";
    public const string TraceabilityBuildRequested = "TraceabilityBuildRequested";
    public const string TraceabilityBuildCompleted = "TraceabilityBuildCompleted";
    public const string JobFailed = "JobFailed";
}

// ─── Payload Records ─────────────────────────────────────────────────

public record SourceInfo(
    [property: JsonPropertyName("sourceId")] Guid SourceId,
    [property: JsonPropertyName("fileName")] string FileName,
    [property: JsonPropertyName("fileType")] string FileType,
    [property: JsonPropertyName("storagePath")] string StoragePath
);

// 1) JobCreated
public record JobCreatedPayload(
    [property: JsonPropertyName("jobId")] Guid JobId
);

// 2) SourcesUploaded
public record SourcesUploadedPayload(
    [property: JsonPropertyName("jobId")] Guid JobId,
    [property: JsonPropertyName("sources")] List<SourceInfo> Sources
);

// 3) ExtractionRequested
public record ExtractionRequestedPayload(
    [property: JsonPropertyName("jobId")] Guid JobId,
    [property: JsonPropertyName("sourceId")] Guid SourceId,
    [property: JsonPropertyName("fileName")] string FileName,
    [property: JsonPropertyName("fileType")] string FileType,
    [property: JsonPropertyName("storagePath")] string StoragePath
);

// 4) ExtractionCompleted
public record PageText(
    [property: JsonPropertyName("pageIndex")] int PageIndex,
    [property: JsonPropertyName("text")] string Text
);

public record ExtractionCompletedPayload(
    [property: JsonPropertyName("jobId")] Guid JobId,
    [property: JsonPropertyName("sourceId")] Guid SourceId,
    [property: JsonPropertyName("extractedArtifactPath")] string ExtractedArtifactPath,
    [property: JsonPropertyName("pages")] List<PageText> Pages
);

// 5) ChunkingEmbeddingRequested
public record ChunkingEmbeddingRequestedPayload(
    [property: JsonPropertyName("jobId")] Guid JobId,
    [property: JsonPropertyName("sourceId")] Guid SourceId,
    [property: JsonPropertyName("extractedArtifactPath")] string ExtractedArtifactPath
);

// 6) ChunkingEmbeddingCompleted
public record ChunkingEmbeddingCompletedPayload(
    [property: JsonPropertyName("jobId")] Guid JobId,
    [property: JsonPropertyName("sourceId")] Guid SourceId,
    [property: JsonPropertyName("chunkIds")] List<Guid> ChunkIds
);

// 7) CleaningRequested
public record CleaningRequestedPayload(
    [property: JsonPropertyName("jobId")] Guid JobId,
    [property: JsonPropertyName("sourceId")] Guid SourceId,
    [property: JsonPropertyName("chunkIds")] List<Guid> ChunkIds
);

// 8) CleaningCompleted
public record CleaningCompletedPayload(
    [property: JsonPropertyName("jobId")] Guid JobId,
    [property: JsonPropertyName("sourceId")] Guid SourceId,
    [property: JsonPropertyName("cleanedChunkIds")] List<Guid> CleanedChunkIds
);

// 9) BacklogGenerationRequested
public record BacklogGenerationRequestedPayload(
    [property: JsonPropertyName("jobId")] Guid JobId
);

// 10) BacklogGenerationCompleted
public record BacklogGenerationCompletedPayload(
    [property: JsonPropertyName("jobId")] Guid JobId,
    [property: JsonPropertyName("pbiIds")] List<Guid> PbiIds,
    [property: JsonPropertyName("traceLinkIds")] List<Guid> TraceLinkIds
);

// 11) TestGenerationRequested
public record TestGenerationRequestedPayload(
    [property: JsonPropertyName("jobId")] Guid JobId,
    [property: JsonPropertyName("pbiIds")] List<Guid> PbiIds
);

// 12) TestGenerationCompleted
public record TestGenerationCompletedPayload(
    [property: JsonPropertyName("jobId")] Guid JobId,
    [property: JsonPropertyName("testIds")] List<Guid> TestIds,
    [property: JsonPropertyName("traceLinkIds")] List<Guid> TraceLinkIds
);

// 13) TraceabilityBuildRequested
public record TraceabilityBuildRequestedPayload(
    [property: JsonPropertyName("jobId")] Guid JobId
);

// 14) TraceabilityBuildCompleted
public record TraceabilityBuildCompletedPayload(
    [property: JsonPropertyName("jobId")] Guid JobId,
    [property: JsonPropertyName("totalTraceLinks")] int TotalTraceLinks
);

// 15) JobFailed
public record JobFailedPayload(
    [property: JsonPropertyName("jobId")] Guid JobId,
    [property: JsonPropertyName("error")] string Error,
    [property: JsonPropertyName("failedAgent")] string FailedAgent,
    [property: JsonPropertyName("failedStage")] string FailedStage
);

// ─── Evidence Citation ───────────────────────────────────────────────
public record EvidenceCitation(
    [property: JsonPropertyName("chunkId")] string ChunkId,
    [property: JsonPropertyName("sourceId")] string SourceId,
    [property: JsonPropertyName("pageIndex")] int PageIndex,
    [property: JsonPropertyName("snippet")] string Snippet
);

// ─── LLM Output Schemas ─────────────────────────────────────────────

public record CleaningLlmOutput(
    [property: JsonPropertyName("cleanedText")] string CleanedText,
    [property: JsonPropertyName("requirements")] List<string> Requirements,
    [property: JsonPropertyName("notes")] List<string> Notes
);

public record FieldEvidence(
    [property: JsonPropertyName("title")] List<EvidenceCitation> Title,
    [property: JsonPropertyName("description")] List<EvidenceCitation> Description,
    [property: JsonPropertyName("acceptanceCriteria")] List<EvidenceCitation> AcceptanceCriteria,
    [property: JsonPropertyName("dependencies")] List<EvidenceCitation> Dependencies
);

public record PbiLlmItem(
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("description")] string Description,
    [property: JsonPropertyName("acceptanceCriteria")] List<string> AcceptanceCriteria,
    [property: JsonPropertyName("priority")] string Priority,
    [property: JsonPropertyName("size")] string Size,
    [property: JsonPropertyName("dependencies")] List<string> Dependencies,
    [property: JsonPropertyName("confidenceScore")] float ConfidenceScore,
    [property: JsonPropertyName("evidence")] List<EvidenceCitation> Evidence,
    [property: JsonPropertyName("fieldEvidence")] FieldEvidence FieldEvidence,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("missingInfo")] List<string> MissingInfo
);

public record BacklogLlmOutput(
    [property: JsonPropertyName("pbis")] List<PbiLlmItem> Pbis
);

public record TestStepLlm(
    [property: JsonPropertyName("step")] string Step,
    [property: JsonPropertyName("evidence")] List<EvidenceCitation> Evidence
);

public record TestExpectedLlm(
    [property: JsonPropertyName("outcome")] string Outcome,
    [property: JsonPropertyName("evidence")] List<EvidenceCitation> Evidence
);

public record TestLlmItem(
    [property: JsonPropertyName("pbiId")] string PbiId,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("steps")] List<TestStepLlm> Steps,
    [property: JsonPropertyName("expected")] List<TestExpectedLlm> Expected,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("missingInfo")] List<string> MissingInfo
);

public record TestGenerationLlmOutput(
    [property: JsonPropertyName("tests")] List<TestLlmItem> Tests
);
