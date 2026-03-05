namespace ALMora.Shared.Contracts;

public class MinioSettings
{
    public string Endpoint { get; set; } = "minio:9000";
    public string AccessKey { get; set; } = "minioadmin";
    public string SecretKey { get; set; } = "minioadmin";
    public string BucketName { get; set; } = "almora";
    public bool UseSSL { get; set; } = false;
}

public class RabbitMqSettings
{
    public string HostName { get; set; } = "rabbitmq";
    public int Port { get; set; } = 5672;
    public string UserName { get; set; } = "guest";
    public string Password { get; set; } = "guest";
    public string VirtualHost { get; set; } = "/";
    public int RetryCount { get; set; } = 3;
    public int RetryDelayMs { get; set; } = 1000;
}

public class OllamaSettings
{
    public string BaseUrl { get; set; } = "http://ollama:11434";
    public string CleaningModel { get; set; } = "gemma3:1b";
    public string GenerationModel { get; set; } = "qwen2.5:3b-instruct";
    public string EmbeddingModel { get; set; } = "nomic-embed-text";
    public string FallbackEmbeddingModel { get; set; } = "mxbai-embed-large";
    public int EmbeddingDimensions { get; set; } = 768;
    public int MaxRetries { get; set; } = 3;
    public int TimeoutSeconds { get; set; } = 120;
}

public class ChunkingSettings
{
    public int ChunkSize { get; set; } = 1000;
    public int ChunkOverlap { get; set; } = 150;
    public int MinChunkSize { get; set; } = 800;
    public int MaxChunkSize { get; set; } = 1200;
}

public class VectorSearchSettings
{
    public int TopK { get; set; } = 10;
    public double SimilarityThreshold { get; set; } = 0.3;
}

public class JwtSettings
{
    public bool Enabled { get; set; } = false;
    public string Secret { get; set; } = "almora-dev-secret-key-32-chars-min!";
    public string Issuer { get; set; } = "almora-api";
    public string Audience { get; set; } = "almora-clients";
    public int ExpiryMinutes { get; set; } = 60;
}

public class ApiSettings
{
    public int MaxSourcesPerJob { get; set; } = 3;
    public long MaxFileSizeBytes { get; set; } = 52_428_800; // 50MB
    public string[] AllowedFileExtensions { get; set; } = [".pdf", ".msg", ".txt"];
    public string WorkerCallbackBaseUrl { get; set; } = "http://backend-api:8080";
}
