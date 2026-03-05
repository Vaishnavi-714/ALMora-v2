using ALMora.Api.Hubs;
using ALMora.Api.Middleware;
using ALMora.Api.Services;
using ALMora.Shared.Contracts;
using ALMora.Shared.Data;
using ALMora.Shared.Infrastructure;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

// ─── Configuration ──────────────────────────────────────────
builder.Configuration
    .AddJsonFile("appsettings.json", optional: true)
    .AddEnvironmentVariables();

// ─── Shared services (DB, MinIO, Ollama, RabbitMQ, VectorSearch) ──
builder.Services.AddAlMoraShared(builder.Configuration);

// ─── API Services ───────────────────────────────────────────
builder.Services.AddScoped<IJobService, JobService>();
builder.Services.AddScoped<ISourceService, SourceService>();
builder.Services.AddScoped<IExportService, ExportService>();

// ─── Controllers + JSON ─────────────────────────────────────
builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
        options.JsonSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
    });

// ─── Swagger/OpenAPI ────────────────────────────────────────
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new() { Title = "ALMora API", Version = "v1", Description = "AI-native ALM Platform API" });
});

// ─── SignalR ────────────────────────────────────────────────
builder.Services.AddSignalR();

// ─── CORS ────────────────────────────────────────────────────
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyMethod()
              .AllowAnyHeader();
    });
    options.AddPolicy("SignalR", policy =>
    {
        policy.SetIsOriginAllowed(_ => true)
              .AllowAnyMethod()
              .AllowAnyHeader()
              .AllowCredentials();
    });
});

// ─── JWT Authentication (dev mode bypass) ────────────────────
var jwtSettings = builder.Configuration.GetSection("Jwt").Get<JwtSettings>() ?? new JwtSettings();
if (jwtSettings.Enabled)
{
    builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
        .AddJwtBearer(options =>
        {
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                ValidIssuer = jwtSettings.Issuer,
                ValidAudience = jwtSettings.Audience,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings.Secret))
            };
        });
    builder.Services.AddAuthorization();
}

// ─── Health Checks ──────────────────────────────────────────
var connStr = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? "Host=postgres;Port=5432;Database=almora;Username=almora;Password=almora";

builder.Services.AddHealthChecks()
    .AddNpgSql(connStr, name: "postgres")
    .AddRabbitMQ(new Uri($"amqp://{builder.Configuration["RabbitMQ:UserName"] ?? "guest"}:{builder.Configuration["RabbitMQ:Password"] ?? "guest"}@{builder.Configuration["RabbitMQ:HostName"] ?? "rabbitmq"}:{builder.Configuration["RabbitMQ:Port"] ?? "5672"}/"), name: "rabbitmq");

// ─── Request size limits ────────────────────────────────────
builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestBodySize = 52_428_800; // 50MB
});

// ─── Logging ────────────────────────────────────────────────
builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Logging.AddDebug();

var app = builder.Build();

// ─── Middleware Pipeline ────────────────────────────────────
app.UseMiddleware<CorrelationIdMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(c => c.SwaggerEndpoint("/swagger/v1/swagger.json", "ALMora API v1"));
}

app.UseCors();

if (jwtSettings.Enabled)
{
    app.UseAuthentication();
    app.UseAuthorization();
}

app.MapControllers();
app.MapHub<JobsHub>("/hubs/jobs").RequireCors("SignalR");
app.MapHealthChecks("/health");

// ─── Database Migration on Startup ──────────────────────────
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AlMoraDbContext>();
    try
    {
        await db.Database.MigrateAsync();
        app.Logger.LogInformation("Database migrations applied successfully");
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "Failed to apply database migrations");
    }

    // Ensure MinIO bucket exists
    var minio = scope.ServiceProvider.GetRequiredService<IMinioStorageService>();
    try
    {
        await minio.EnsureBucketExistsAsync();
    }
    catch (Exception ex)
    {
        app.Logger.LogWarning(ex, "MinIO bucket creation failed (will retry on first use)");
    }
}

app.Logger.LogInformation("ALMora API started on {Urls}", string.Join(", ", app.Urls));
await app.RunAsync();
