using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable enable

namespace ALMora.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Enable pgvector extension
            migrationBuilder.Sql("CREATE EXTENSION IF NOT EXISTS vector;");

            migrationBuilder.CreateTable(
                name: "jobs",
                columns: table => new
                {
                    job_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    stage = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    completed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    error = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_jobs", x => x.job_id);
                });

            migrationBuilder.CreateTable(
                name: "processed_messages",
                columns: table => new
                {
                    message_id = table.Column<Guid>(type: "uuid", nullable: false),
                    processed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    agent = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_processed_messages", x => x.message_id);
                });

            migrationBuilder.CreateTable(
                name: "job_sources",
                columns: table => new
                {
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    job_id = table.Column<Guid>(type: "uuid", nullable: false),
                    file_name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    file_type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    storage_path = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    uploaded_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_job_sources", x => x.source_id);
                    table.ForeignKey(
                        name: "FK_job_sources_jobs_job_id",
                        column: x => x.job_id,
                        principalTable: "jobs",
                        principalColumn: "job_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "pbis",
                columns: table => new
                {
                    pbi_id = table.Column<Guid>(type: "uuid", nullable: false),
                    job_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    description = table.Column<string>(type: "text", nullable: false),
                    acceptance_criteria_json = table.Column<string>(type: "jsonb", nullable: false),
                    priority = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    size = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    dependencies_json = table.Column<string>(type: "jsonb", nullable: false),
                    confidence_score = table.Column<float>(type: "real", nullable: false),
                    status = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pbis", x => x.pbi_id);
                    table.ForeignKey(
                        name: "FK_pbis_jobs_job_id",
                        column: x => x.job_id,
                        principalTable: "jobs",
                        principalColumn: "job_id",
                        onDelete: ReferentialAction.Cascade);
                });

            // Use raw SQL for vector column since EF Core migrations may not handle it natively
            migrationBuilder.CreateTable(
                name: "extracted_chunks",
                columns: table => new
                {
                    chunk_id = table.Column<Guid>(type: "uuid", nullable: false),
                    job_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    page_index = table.Column<int>(type: "integer", nullable: false),
                    chunk_text = table.Column<string>(type: "text", nullable: false),
                    cleaned_text = table.Column<string>(type: "text", nullable: true),
                    chunk_hash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_extracted_chunks", x => x.chunk_id);
                    table.ForeignKey(
                        name: "FK_extracted_chunks_jobs_job_id",
                        column: x => x.job_id,
                        principalTable: "jobs",
                        principalColumn: "job_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_extracted_chunks_job_sources_source_id",
                        column: x => x.source_id,
                        principalTable: "job_sources",
                        principalColumn: "source_id",
                        onDelete: ReferentialAction.Cascade);
                });

            // Add vector column via raw SQL
            migrationBuilder.Sql("ALTER TABLE extracted_chunks ADD COLUMN embedding vector(768);");

            migrationBuilder.CreateTable(
                name: "test_cases",
                columns: table => new
                {
                    test_id = table.Column<Guid>(type: "uuid", nullable: false),
                    job_id = table.Column<Guid>(type: "uuid", nullable: false),
                    pbi_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    steps_json = table.Column<string>(type: "jsonb", nullable: false),
                    expected_json = table.Column<string>(type: "jsonb", nullable: false),
                    type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    status = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_test_cases", x => x.test_id);
                    table.ForeignKey(
                        name: "FK_test_cases_pbis_pbi_id",
                        column: x => x.pbi_id,
                        principalTable: "pbis",
                        principalColumn: "pbi_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "trace_links",
                columns: table => new
                {
                    trace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    pbi_id = table.Column<Guid>(type: "uuid", nullable: false),
                    chunk_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    page_index = table.Column<int>(type: "integer", nullable: false),
                    evidence_snippet = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_trace_links", x => x.trace_id);
                    table.ForeignKey(
                        name: "FK_trace_links_pbis_pbi_id",
                        column: x => x.pbi_id,
                        principalTable: "pbis",
                        principalColumn: "pbi_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_trace_links_extracted_chunks_chunk_id",
                        column: x => x.chunk_id,
                        principalTable: "extracted_chunks",
                        principalColumn: "chunk_id",
                        onDelete: ReferentialAction.Cascade);
                });

            // ─── Indexes ─────────────────────────────────────────

            migrationBuilder.CreateIndex(
                name: "ix_extracted_chunks_job_source_page",
                table: "extracted_chunks",
                columns: new[] { "job_id", "source_id", "page_index" });

            migrationBuilder.CreateIndex(
                name: "ix_extracted_chunks_unique_hash",
                table: "extracted_chunks",
                columns: new[] { "job_id", "source_id", "chunk_hash" },
                unique: true);

            // HNSW vector index for cosine similarity
            migrationBuilder.Sql(
                "CREATE INDEX ix_extracted_chunks_embedding_hnsw ON extracted_chunks USING hnsw (embedding vector_cosine_ops);");

            migrationBuilder.CreateIndex(
                name: "ix_trace_links_pbi_id",
                table: "trace_links",
                column: "pbi_id");

            migrationBuilder.CreateIndex(
                name: "ix_trace_links_chunk_id",
                table: "trace_links",
                column: "chunk_id");

            migrationBuilder.CreateIndex(
                name: "IX_job_sources_job_id",
                table: "job_sources",
                column: "job_id");

            migrationBuilder.CreateIndex(
                name: "IX_pbis_job_id",
                table: "pbis",
                column: "job_id");

            migrationBuilder.CreateIndex(
                name: "IX_test_cases_pbi_id",
                table: "test_cases",
                column: "pbi_id");

            migrationBuilder.CreateIndex(
                name: "IX_extracted_chunks_job_id",
                table: "extracted_chunks",
                column: "job_id");

            migrationBuilder.CreateIndex(
                name: "IX_extracted_chunks_source_id",
                table: "extracted_chunks",
                column: "source_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "trace_links");
            migrationBuilder.DropTable(name: "test_cases");
            migrationBuilder.DropTable(name: "extracted_chunks");
            migrationBuilder.DropTable(name: "pbis");
            migrationBuilder.DropTable(name: "job_sources");
            migrationBuilder.DropTable(name: "processed_messages");
            migrationBuilder.DropTable(name: "jobs");
            migrationBuilder.Sql("DROP EXTENSION IF EXISTS vector;");
        }
    }
}
