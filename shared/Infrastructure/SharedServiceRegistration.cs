using Amazon.S3;
using ALMora.Shared.Contracts;
using ALMora.Shared.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ALMora.Shared.Infrastructure;

public static class SharedServiceRegistration
{
    public static IServiceCollection AddAlMoraShared(this IServiceCollection services, IConfiguration configuration)
    {
        // Configuration bindings
        services.Configure<MinioSettings>(configuration.GetSection("Minio"));
        services.Configure<RabbitMqSettings>(configuration.GetSection("RabbitMQ"));
        services.Configure<OllamaSettings>(configuration.GetSection("Ollama"));
        services.Configure<ChunkingSettings>(configuration.GetSection("Chunking"));
        services.Configure<VectorSearchSettings>(configuration.GetSection("VectorSearch"));
        services.Configure<JwtSettings>(configuration.GetSection("Jwt"));
        services.Configure<ApiSettings>(configuration.GetSection("Api"));

        // Database
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? "Host=postgres;Port=5432;Database=almora;Username=almora;Password=almora";

        services.AddDbContext<AlMoraDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql =>
            {
                npgsql.UseVector();
                npgsql.EnableRetryOnFailure(3);
                npgsql.MigrationsAssembly("ALMora.Shared");
            }));

        // MinIO / S3
        var minioSettings = configuration.GetSection("Minio").Get<MinioSettings>() ?? new MinioSettings();
        services.AddSingleton<IAmazonS3>(sp =>
        {
            var config = new AmazonS3Config
            {
                ServiceURL = $"http{(minioSettings.UseSSL ? "s" : "")}://{minioSettings.Endpoint}",
                ForcePathStyle = true,
                UseHttp = !minioSettings.UseSSL
            };
            return new AmazonS3Client(minioSettings.AccessKey, minioSettings.SecretKey, config);
        });
        services.AddSingleton<IMinioStorageService, MinioStorageService>();

        // Ollama
        services.AddHttpClient<IOllamaClient, OllamaClient>();

        // Vector search
        services.AddScoped<IVectorSearchService, VectorSearchService>();

        // RabbitMQ
        services.AddSingleton<IMessagePublisher, RabbitMqPublisher>();

        return services;
    }
}
