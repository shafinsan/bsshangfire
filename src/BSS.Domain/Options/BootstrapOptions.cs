namespace BSS.Domain.Options;

public sealed class DatabaseOptions
{
    public const string SectionName = "ConnectionStrings";
    public string BssMvc { get; set; } = string.Empty;
    public string Hangfire { get; set; } = string.Empty;
}

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";
    public string Issuer { get; set; } = string.Empty;
    public string Audience { get; set; } = string.Empty;
    public string SigningKey { get; set; } = string.Empty;
    public int ExpiryMinutes { get; set; } = 480;
}

public sealed class AdminAuthOptions
{
    public const string SectionName = "AdminAuth";
    public string Username { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string Role { get; set; } = "Admin";
    public bool RequireLogin { get; set; } = true;
}

public sealed class ScaleOptions
{
    public const string SectionName = "Scale";
    public int DefaultPageSize { get; set; } = 25;
    public int MaxPageSize { get; set; } = 200;
    public int SettingsCacheSeconds { get; set; } = 60;
    public int BulkBatchSize { get; set; } = 2000;
    public int SmsMaxConcurrency { get; set; } = 8;
    public int IngestionQueueCapacity { get; set; } = 100_000;
    public int RateLimitPermitPerMinute { get; set; } = 300;
    public int DeviceIngestionPermitPerMinute { get; set; } = 2000;
    public int DashboardCacheSeconds { get; set; } = 5;
}

public sealed class DeviceAgentOptions
{
    public const string SectionName = "DeviceAgent";
    public string ApiBaseUrl { get; set; } = string.Empty;
    public string AgentApiKey { get; set; } = string.Empty;
    public string LocalBufferDbPath { get; set; } = string.Empty;
    public int FlushBatchSize { get; set; } = 500;
    public int FlushIntervalSeconds { get; set; } = 5;
    public int DevicePollIntervalSeconds { get; set; } = 300;
    public bool EnableSimulatorFallback { get; set; } = false;
}
