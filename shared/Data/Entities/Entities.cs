using ALMora.Shared.Contracts;
using Pgvector;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ALMora.Shared.Data.Entities;

[Table("jobs")]
public class Job
{
    [Key]
    [Column("job_id")]
    public Guid JobId { get; set; } = Guid.NewGuid();

    [Column("status")]
    public JobStatus Status { get; set; } = JobStatus.Created;

    [Column("stage")]
    public JobStage Stage { get; set; } = JobStage.Uploading;

    [Column("created_at")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [Column("completed_at")]
    public DateTime? CompletedAt { get; set; }

    [Column("error")]
    public string? Error { get; set; }

    public ICollection<JobSource> Sources { get; set; } = new List<JobSource>();
    public ICollection<ExtractedChunk> Chunks { get; set; } = new List<ExtractedChunk>();
    public ICollection<Pbi> Pbis { get; set; } = new List<Pbi>();
}

[Table("job_sources")]
public class JobSource
{
    [Key]
    [Column("source_id")]
    public Guid SourceId { get; set; } = Guid.NewGuid();

    [Column("job_id")]
    public Guid JobId { get; set; }

    [Column("file_name")]
    [MaxLength(500)]
    public string FileName { get; set; } = string.Empty;

    [Column("file_type")]
    public FileType FileType { get; set; }

    [Column("storage_path")]
    [MaxLength(1000)]
    public string StoragePath { get; set; } = string.Empty;

    [Column("uploaded_at")]
    public DateTime UploadedAt { get; set; } = DateTime.UtcNow;

    [ForeignKey(nameof(JobId))]
    public Job Job { get; set; } = null!;

    public ICollection<ExtractedChunk> Chunks { get; set; } = new List<ExtractedChunk>();
}

[Table("extracted_chunks")]
public class ExtractedChunk
{
    [Key]
    [Column("chunk_id")]
    public Guid ChunkId { get; set; } = Guid.NewGuid();

    [Column("job_id")]
    public Guid JobId { get; set; }

    [Column("source_id")]
    public Guid SourceId { get; set; }

    [Column("page_index")]
    public int PageIndex { get; set; }

    [Column("chunk_text")]
    public string ChunkText { get; set; } = string.Empty;

    [Column("cleaned_text")]
    public string? CleanedText { get; set; }

    [Column("chunk_hash")]
    [MaxLength(128)]
    public string ChunkHash { get; set; } = string.Empty;

    [Column("embedding", TypeName = "vector(768)")]
    public Vector? Embedding { get; set; }

    [Column("created_at")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [ForeignKey(nameof(JobId))]
    public Job Job { get; set; } = null!;

    [ForeignKey(nameof(SourceId))]
    public JobSource Source { get; set; } = null!;

    public ICollection<TraceLink> TraceLinks { get; set; } = new List<TraceLink>();
}

[Table("pbis")]
public class Pbi
{
    [Key]
    [Column("pbi_id")]
    public Guid PbiId { get; set; } = Guid.NewGuid();

    [Column("job_id")]
    public Guid JobId { get; set; }

    [Column("title")]
    [MaxLength(500)]
    public string Title { get; set; } = string.Empty;

    [Column("description")]
    public string Description { get; set; } = string.Empty;

    [Column("acceptance_criteria_json", TypeName = "jsonb")]
    public string AcceptanceCriteriaJson { get; set; } = "[]";

    [Column("priority")]
    public Priority Priority { get; set; }

    [Column("size")]
    public PbiSize Size { get; set; }

    [Column("dependencies_json", TypeName = "jsonb")]
    public string DependenciesJson { get; set; } = "[]";

    [Column("confidence_score")]
    public float ConfidenceScore { get; set; }

    [Column("status")]
    public PbiStatus Status { get; set; } = PbiStatus.Generated;

    [Column("created_at")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [ForeignKey(nameof(JobId))]
    public Job Job { get; set; } = null!;

    public ICollection<TestCase> TestCases { get; set; } = new List<TestCase>();
    public ICollection<TraceLink> TraceLinks { get; set; } = new List<TraceLink>();
}

[Table("test_cases")]
public class TestCase
{
    [Key]
    [Column("test_id")]
    public Guid TestId { get; set; } = Guid.NewGuid();

    [Column("job_id")]
    public Guid JobId { get; set; }

    [Column("pbi_id")]
    public Guid PbiId { get; set; }

    [Column("title")]
    [MaxLength(500)]
    public string Title { get; set; } = string.Empty;

    [Column("steps_json", TypeName = "jsonb")]
    public string StepsJson { get; set; } = "[]";

    [Column("expected_json", TypeName = "jsonb")]
    public string ExpectedJson { get; set; } = "[]";

    [Column("type")]
    public TestType Type { get; set; }

    [Column("status")]
    public TestStatus Status { get; set; } = TestStatus.Generated;

    [Column("created_at")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [ForeignKey(nameof(PbiId))]
    public Pbi Pbi { get; set; } = null!;
}

[Table("trace_links")]
public class TraceLink
{
    [Key]
    [Column("trace_id")]
    public Guid TraceId { get; set; } = Guid.NewGuid();

    [Column("pbi_id")]
    public Guid PbiId { get; set; }

    [Column("chunk_id")]
    public Guid ChunkId { get; set; }

    [Column("source_id")]
    public Guid SourceId { get; set; }

    [Column("page_index")]
    public int PageIndex { get; set; }

    [Column("evidence_snippet")]
    public string EvidenceSnippet { get; set; } = string.Empty;

    [ForeignKey(nameof(PbiId))]
    public Pbi Pbi { get; set; } = null!;

    [ForeignKey(nameof(ChunkId))]
    public ExtractedChunk Chunk { get; set; } = null!;
}

[Table("processed_messages")]
public class ProcessedMessage
{
    [Key]
    [Column("message_id")]
    public Guid MessageId { get; set; }

    [Column("processed_at")]
    public DateTime ProcessedAt { get; set; } = DateTime.UtcNow;

    [Column("agent")]
    [MaxLength(100)]
    public string Agent { get; set; } = string.Empty;
}
