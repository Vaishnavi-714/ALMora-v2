using ALMora.Shared.Contracts;
using ALMora.Shared.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ALMora.Shared.Data;

public class AlMoraDbContext : DbContext
{
    public AlMoraDbContext(DbContextOptions<AlMoraDbContext> options) : base(options) { }

    public DbSet<Job> Jobs => Set<Job>();
    public DbSet<JobSource> JobSources => Set<JobSource>();
    public DbSet<ExtractedChunk> ExtractedChunks => Set<ExtractedChunk>();
    public DbSet<Pbi> Pbis => Set<Pbi>();
    public DbSet<TestCase> TestCases => Set<TestCase>();
    public DbSet<TraceLink> TraceLinks => Set<TraceLink>();
    public DbSet<ProcessedMessage> ProcessedMessages => Set<ProcessedMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Enable pgvector extension
        modelBuilder.HasPostgresExtension("vector");

        // === Enum conversions (store as string) ===
        modelBuilder.Entity<Job>(e =>
        {
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(50);
            e.Property(x => x.Stage).HasConversion<string>().HasMaxLength(50);
        });

        modelBuilder.Entity<JobSource>(e =>
        {
            e.Property(x => x.FileType).HasConversion<string>().HasMaxLength(50);
        });

        modelBuilder.Entity<Pbi>(e =>
        {
            e.Property(x => x.Priority).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Size).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(50);
        });

        modelBuilder.Entity<TestCase>(e =>
        {
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(50);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(50);
        });

        // === Indexes ===

        // ExtractedChunks: composite index for query performance
        modelBuilder.Entity<ExtractedChunk>(e =>
        {
            e.HasIndex(x => new { x.JobId, x.SourceId, x.PageIndex })
                .HasDatabaseName("ix_extracted_chunks_job_source_page");

            // Unique constraint on (JobId, SourceId, ChunkHash)
            e.HasIndex(x => new { x.JobId, x.SourceId, x.ChunkHash })
                .IsUnique()
                .HasDatabaseName("ix_extracted_chunks_unique_hash");

            // pgvector index (HNSW) on embedding column
            e.HasIndex(x => x.Embedding)
                .HasMethod("hnsw")
                .HasOperators("vector_cosine_ops")
                .HasDatabaseName("ix_extracted_chunks_embedding_hnsw");
        });

        // TraceLinks indexes
        modelBuilder.Entity<TraceLink>(e =>
        {
            e.HasIndex(x => x.PbiId).HasDatabaseName("ix_trace_links_pbi_id");
            e.HasIndex(x => x.ChunkId).HasDatabaseName("ix_trace_links_chunk_id");
        });

        // Relationships
        modelBuilder.Entity<JobSource>()
            .HasOne(s => s.Job)
            .WithMany(j => j.Sources)
            .HasForeignKey(s => s.JobId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<ExtractedChunk>()
            .HasOne(c => c.Job)
            .WithMany(j => j.Chunks)
            .HasForeignKey(c => c.JobId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<ExtractedChunk>()
            .HasOne(c => c.Source)
            .WithMany(s => s.Chunks)
            .HasForeignKey(c => c.SourceId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<Pbi>()
            .HasOne(p => p.Job)
            .WithMany(j => j.Pbis)
            .HasForeignKey(p => p.JobId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<TestCase>()
            .HasOne(t => t.Pbi)
            .WithMany(p => p.TestCases)
            .HasForeignKey(t => t.PbiId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<TraceLink>()
            .HasOne(t => t.Pbi)
            .WithMany(p => p.TraceLinks)
            .HasForeignKey(t => t.PbiId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<TraceLink>()
            .HasOne(t => t.Chunk)
            .WithMany(c => c.TraceLinks)
            .HasForeignKey(t => t.ChunkId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
