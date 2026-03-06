using ALMora.Shared.Contracts;
using ALMora.Shared.Data;
using ALMora.Shared.Infrastructure;
using ALMora.Worker.Agents;
using Microsoft.EntityFrameworkCore;
using Polly;
using Polly.Extensions.Http;

var builder = Host.CreateApplicationBuilder(args);

// ─── Configuration ──────────────────────────────────────────
builder.Configuration
    .AddJsonFile("appsettings.json", optional: true)
    .AddEnvironmentVariables();

// ─── Shared services (DB, MinIO, Ollama, RabbitMQ, VectorSearch) ──
builder.Services.AddAlMoraShared(builder.Configuration);

// ─── HttpClient factory for API callbacks ───────────────────
builder.Services.AddHttpClient("ApiClient", client =>
{
    // Shorter timeout ensures RabbitMQ heartbeats aren't blocked!
    client.Timeout = TimeSpan.FromSeconds(15);
})
.AddPolicyHandler(HttpPolicyExtensions
    .HandleTransientHttpError()
    .Or<TaskCanceledException>() // Catch timeouts
    .WaitAndRetryAsync(3, retryAttempt => TimeSpan.FromSeconds(Math.Pow(2, retryAttempt)), 
    onRetry: (outcome, timespan, retryAttempt, context) =>
    {
        Console.WriteLine($"[Polly] API call failed. Retrying in {timespan.TotalSeconds}s (Attempt {retryAttempt})");
    }));

// ─── Register all agents as hosted services ─────────────────
builder.Services.AddHostedService<IngestionAgent>();
builder.Services.AddHostedService<ExtractionAgent>();
builder.Services.AddHostedService<ChunkingEmbeddingAgent>();
builder.Services.AddHostedService<CleaningAgent>();
builder.Services.AddHostedService<BacklogGenerationAgent>();
builder.Services.AddHostedService<TestGenerationAgent>();
builder.Services.AddHostedService<TraceabilityAgent>();

// ─── Logging ────────────────────────────────────────────────
builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Logging.AddDebug();

var host = builder.Build();

// ─── Ensure database is ready ───────────────────────────────
using (var scope = host.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AlMoraDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();

    // Retry database connection
    var maxRetries = 10;
    for (int i = 0; i < maxRetries; i++)
    {
        try
        {
            await db.Database.MigrateAsync();
            logger.LogInformation("Database migrations applied successfully");
            break;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Database not ready (attempt {Attempt}/{Max}), retrying in 5s...", i + 1, maxRetries);
            await Task.Delay(5000);
        }
    }

    // Ensure MinIO bucket
    try
    {
        var minio = scope.ServiceProvider.GetRequiredService<IMinioStorageService>();
        await minio.EnsureBucketExistsAsync();
    }
    catch (Exception ex)
    {
        logger.LogWarning(ex, "MinIO bucket creation failed (will retry on first use)");
    }
}

Console.WriteLine("ALMora Worker Service started - all agents listening");
await host.RunAsync();
