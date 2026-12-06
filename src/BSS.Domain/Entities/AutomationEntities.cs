using BSS.Domain.Enums;

namespace BSS.Domain.Entities;

public class AutomationSetting
{
    public string Key { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public string DataType { get; set; } = "string";
    public string Description { get; set; } = string.Empty;
    public bool IsSensitive { get; set; }
    public DateTime UpdatedAt { get; set; }
    public string UpdatedBy { get; set; } = "system";
}

public class JobScheduleConfig
{
    public string JobKey { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string ServiceShortName { get; set; } = string.Empty;
    public string CronExpression { get; set; } = string.Empty;
    public string? TriggerDaysCsv { get; set; }
    public bool RunOnMonthEnd { get; set; }
    public bool IsEnabled { get; set; }
    public string TimeZoneId { get; set; } = string.Empty;
    public DateTime? LastRunAt { get; set; }
    public string? LastStatus { get; set; }
    public string? LastSummary { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class JobExecutionLog
{
    public long ExecutionId { get; set; }
    public string JobKey { get; set; } = string.Empty;
    public string IdempotencyKey { get; set; } = string.Empty;
    public string TriggerSource { get; set; } = "Scheduler";
    public JobExecutionStatus Status { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public int TotalProcessed { get; set; }
    public int SuccessCount { get; set; }
    public int FailedCount { get; set; }
    public int SkippedCount { get; set; }
    public string? SummaryJson { get; set; }
    public string? ErrorDetails { get; set; }
}

public class NotificationOutbox
{
    public long OutboxId { get; set; }
    public NotificationChannel Channel { get; set; }
    public string Recipient { get; set; } = string.Empty;
    public string? Subject { get; set; }
    public string Body { get; set; } = string.Empty;
    public string? MetadataJson { get; set; }
    public OutboxStatus Status { get; set; }
    public int RetryCount { get; set; }
    public int MaxRetries { get; set; }
    public DateTime? NextRetryAt { get; set; }
    public string? LastError { get; set; }
    public string IdempotencyKey { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime? ProcessedAt { get; set; }
}

public class AuditTrail
{
    public long AuditId { get; set; }
    public string Actor { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string EntityName { get; set; } = string.Empty;
    public string EntityKey { get; set; } = string.Empty;
    public string? OldValueJson { get; set; }
    public string? NewValueJson { get; set; }
    public DateTime CreatedAt { get; set; }
}
