using BSS.Domain.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace BSS.DataAccess;

public class DbInitializer : IDbInitializer
{
    private readonly BssDbContext _db;
    private readonly ILogger<DbInitializer> _logger;

    public DbInitializer(BssDbContext db, ILogger<DbInitializer> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task EnsureAutomationSchemaAndSeedAsync(CancellationToken ct = default)
    {
        const string ddlSql = """
            IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = N'auto')
                EXEC(N'CREATE SCHEMA [auto]');

            IF OBJECT_ID(N'[auto].[SystemSettings]', N'U') IS NULL
            BEGIN
                CREATE TABLE [auto].[SystemSettings] (
                    [Key] NVARCHAR(120) NOT NULL PRIMARY KEY,
                    [Category] NVARCHAR(60) NOT NULL,
                    [Value] NVARCHAR(MAX) NOT NULL,
                    [DataType] NVARCHAR(30) NOT NULL,
                    [Description] NVARCHAR(500) NOT NULL,
                    [IsSensitive] BIT NOT NULL DEFAULT 0,
                    [UpdatedAt] DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
                    [UpdatedBy] NVARCHAR(100) NOT NULL DEFAULT N'system'
                );
            END;

            IF OBJECT_ID(N'[auto].[JobScheduleConfigs]', N'U') IS NULL
            BEGIN
                CREATE TABLE [auto].[JobScheduleConfigs] (
                    [JobKey] NVARCHAR(80) NOT NULL PRIMARY KEY,
                    [DisplayName] NVARCHAR(150) NOT NULL,
                    [ServiceShortName] NVARCHAR(100) NOT NULL,
                    [CronExpression] NVARCHAR(60) NOT NULL,
                    [TriggerDaysCsv] NVARCHAR(60) NULL,
                    [RunOnMonthEnd] BIT NOT NULL DEFAULT 0,
                    [IsEnabled] BIT NOT NULL DEFAULT 1,
                    [TimeZoneId] NVARCHAR(80) NOT NULL,
                    [LastRunAt] DATETIME2 NULL,
                    [LastStatus] NVARCHAR(50) NULL,
                    [LastSummary] NVARCHAR(MAX) NULL,
                    [UpdatedAt] DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME()
                );
            END;

            IF OBJECT_ID(N'[auto].[JobExecutionLogs]', N'U') IS NULL
            BEGIN
                CREATE TABLE [auto].[JobExecutionLogs] (
                    [ExecutionId] BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                    [JobKey] NVARCHAR(80) NOT NULL,
                    [IdempotencyKey] NVARCHAR(150) NOT NULL,
                    [TriggerSource] NVARCHAR(40) NOT NULL,
                    [Status] INT NOT NULL,
                    [StartedAt] DATETIME2 NOT NULL,
                    [CompletedAt] DATETIME2 NULL,
                    [TotalProcessed] INT NOT NULL DEFAULT 0,
                    [SuccessCount] INT NOT NULL DEFAULT 0,
                    [FailedCount] INT NOT NULL DEFAULT 0,
                    [SkippedCount] INT NOT NULL DEFAULT 0,
                    [SummaryJson] NVARCHAR(MAX) NULL,
                    [ErrorDetails] NVARCHAR(MAX) NULL
                );
                CREATE INDEX [IX_JobExecutionLogs_Idemp] ON [auto].[JobExecutionLogs]([IdempotencyKey], [Status]);
                CREATE INDEX [IX_JobExecutionLogs_Job_Start] ON [auto].[JobExecutionLogs]([JobKey], [StartedAt] DESC);
            END;

            IF OBJECT_ID(N'[auto].[NotificationOutbox]', N'U') IS NULL
            BEGIN
                CREATE TABLE [auto].[NotificationOutbox] (
                    [OutboxId] BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                    [Channel] INT NOT NULL,
                    [Recipient] NVARCHAR(300) NOT NULL,
                    [Subject] NVARCHAR(300) NULL,
                    [Body] NVARCHAR(MAX) NOT NULL,
                    [MetadataJson] NVARCHAR(MAX) NULL,
                    [Status] INT NOT NULL,
                    [RetryCount] INT NOT NULL DEFAULT 0,
                    [MaxRetries] INT NOT NULL DEFAULT 5,
                    [NextRetryAt] DATETIME2 NULL,
                    [LastError] NVARCHAR(MAX) NULL,
                    [IdempotencyKey] NVARCHAR(200) NOT NULL,
                    [CreatedAt] DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
                    [ProcessedAt] DATETIME2 NULL
                );
                CREATE INDEX [IX_NotificationOutbox_Pending] ON [auto].[NotificationOutbox]([Status], [NextRetryAt]);
                CREATE INDEX [IX_NotificationOutbox_Idemp] ON [auto].[NotificationOutbox]([IdempotencyKey]);
            END;

            IF OBJECT_ID(N'[auto].[AuditTrails]', N'U') IS NULL
            BEGIN
                CREATE TABLE [auto].[AuditTrails] (
                    [AuditId] BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                    [Actor] NVARCHAR(100) NOT NULL,
                    [Action] NVARCHAR(60) NOT NULL,
                    [EntityName] NVARCHAR(100) NOT NULL,
                    [EntityKey] NVARCHAR(120) NOT NULL,
                    [OldValueJson] NVARCHAR(MAX) NULL,
                    [NewValueJson] NVARCHAR(MAX) NULL,
                    [CreatedAt] DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME()
                );
                CREATE INDEX [IX_AuditTrails_CreatedAt] ON [auto].[AuditTrails]([CreatedAt] DESC);
            END;
            """;

        await _db.Database.ExecuteSqlRawAsync(ddlSql, ct);

        // High-scale covering indexes on existing ERP tables in local mvc-test
        const string indexSql = """
            IF OBJECT_ID(N'[dbo].[BSS_ATTENDANCE_ZK]', N'U') IS NOT NULL
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_BSS_ATT_ZK_Sync_Date_Enroll' AND object_id = OBJECT_ID(N'[dbo].[BSS_ATTENDANCE_ZK]'))
                    CREATE NONCLUSTERED INDEX [IX_BSS_ATT_ZK_Sync_Date_Enroll]
                    ON [dbo].[BSS_ATTENDANCE_ZK]([Sync_Status], [Punch_Date], [Enrollment_Number])
                    INCLUDE ([Machine_Number], [Verify_Method], [Punch_Time], [Work_Code]);

                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_BSS_ATT_ZK_Dedup' AND object_id = OBJECT_ID(N'[dbo].[BSS_ATTENDANCE_ZK]'))
                    CREATE NONCLUSTERED INDEX [IX_BSS_ATT_ZK_Dedup]
                    ON [dbo].[BSS_ATTENDANCE_ZK]([Punch_Date], [Enrollment_Number], [Machine_Number], [Punch_Time]);
            END;

            IF OBJECT_ID(N'[dbo].[BSS_SMS_HISTORY]', N'U') IS NOT NULL
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_BSS_SMS_HIST_SentTo_Date' AND object_id = OBJECT_ID(N'[dbo].[BSS_SMS_HISTORY]'))
                    CREATE NONCLUSTERED INDEX [IX_BSS_SMS_HIST_SentTo_Date]
                    ON [dbo].[BSS_SMS_HISTORY]([SENT_TO], [CREATION_DATE])
                    INCLUDE ([SEND_COUNT], [IS_SEND]);
            END;

            IF OBJECT_ID(N'[dbo].[BSS_DUE_SMS_HISTORY]', N'U') IS NOT NULL
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_BSS_DUE_SMS_HIST_Date_Type' AND object_id = OBJECT_ID(N'[dbo].[BSS_DUE_SMS_HISTORY]'))
                    CREATE NONCLUSTERED INDEX [IX_BSS_DUE_SMS_HIST_Date_Type]
                    ON [dbo].[BSS_DUE_SMS_HISTORY]([SmsSendingDate], [DueType], [StudentId])
                    INCLUDE ([ResponseMessage], [IsError]);
            END;
            """;

        await _db.Database.ExecuteSqlRawAsync(indexSql, ct);

        await SeedDefaultSettingsAsync(ct);
        await SeedDefaultSchedulesAsync(ct);
    }

    private async Task SeedDefaultSettingsAsync(CancellationToken ct)
    {
        var defaults = new (string Key, string Category, string Value, string DataType, string Description, bool IsSensitive)[]
        {
            // Notifications & Safety
            ("Notifications:DryRunMode", "Notifications", "true", "bool", "When true, SMS and Email dispatches are simulated & logged without contacting external carriers or parents.", false),
            ("Notifications:WhitelistOnlyMode", "Notifications", "true", "bool", "When true, live outbound SMS and Email are strictly restricted to addresses listed in TestSmsRecipient / TestEmailRecipient.", false),
            ("Notifications:TestSmsRecipient", "Notifications", "", "string", "Comma or semicolon separated phone number(s) authorized for safe single-shot SMS testing.", false),
            ("Notifications:TestEmailRecipient", "Notifications", "", "string", "Comma or semicolon separated email address(es) authorized for safe single-shot Email testing.", false),
            ("Notifications:ErrorAlertRecipients", "Notifications", "", "string", "Comma or semicolon separated emails for system error and execution log alerts.", false),
            ("Notifications:SmtpHost", "Notifications", "smtp.gmail.com", "string", "SMTP server hostname.", false),
            ("Notifications:SmtpPort", "Notifications", "587", "int", "SMTP server port (e.g. 587 for STARTTLS).", false),
            ("Notifications:SmtpUseSsl", "Notifications", "true", "bool", "Enable STARTTLS/SSL for SMTP delivery.", false),
            ("Notifications:SenderDisplayName", "Notifications", "BSS Automation", "string", "Display name shown on outgoing automated emails.", false),
            ("Notifications:SendExecutionLogEmail", "Notifications", "false", "bool", "Email summary execution logs after scheduled runs.", false),

            // SMS Policy (without SMS Gateway setup UI - managed via existing bss-sms / BSS_SMS_GATEWAY_SETUP)
            ("Sms:PunchDailyCap", "SMS Policy", "1", "int", "Maximum instant punch alert SMS messages per enrollment number per day.", false),
            ("Sms:EnableRealtimePunchSms", "SMS Policy", "true", "bool", "Queue real-time SMS alerts when new biometric punches arrive.", false),
            ("Sms:MaxConcurrency", "SMS Policy", "8", "int", "Maximum concurrent outbound SMS HTTP requests per batch.", false),
            ("Sms:HttpTimeoutSeconds", "SMS Policy", "20", "int", "HTTP timeout in seconds for SMS gateway API calls.", false),
            ("Sms:SslWirelessDomain", "SMS Policy", "https://smsplus.sslwireless.com", "string", "Base domain for SSLWireless v3 API gateway.", false),
            ("Sms:RtComBaseUrl", "SMS Policy", "https://api.rtcom.xyz/onetomany", "string", "Base URL for RT Communications SMS gateway.", false),

            // Biometric Device & Attendance Rules
            ("Attendance:EmployeePrefix", "Attendance", "2200", "string", "Biometric enrollment prefix identifying employees.", false),
            ("Attendance:StudentPrefix", "Attendance", "1100", "string", "Biometric enrollment prefix identifying students.", false),
            ("Attendance:IncludeStudentReconciliation", "Attendance", "false", "bool", "Whether batch reconciliation also tracks student punches.", false),
            ("Attendance:ReconciliationLookbackDays", "Attendance", "31", "int", "Default number of past days scanned for unsynced punches.", false),
            ("Attendance:ReconciliationBatchSize", "Attendance", "2000", "int", "Number of unsynced punches processed per transaction batch.", false),
            ("Attendance:LateGraceMinutes", "Attendance", "0", "int", "Grace minutes subtracted before marking an employee late.", false),
            ("Attendance:EmployeePunchSmsTemplate", "Templates", "Hello, {Name} (ID: {ShortId}) your attendance has been recorded: {Date} at {Time}.\n\nRegards,\nBSS.", "text", "Instant SMS template sent to employees on biometric punch.", false),
            ("Attendance:StudentPunchSmsTemplate", "Templates", "We are pleased to notify you that your child ({Name}, ID: {ShortId}) has been marked present today: {Date} at {Time}.\n\nRegards,\nBSS.", "text", "Instant SMS template sent to student guardians on biometric punch.", false),
            ("Attendance:FallbackPunchSmsTemplate", "Templates", "Your attendance was recorded on {Date} at {Time}.\nRegards,\nBSS.", "text", "Fallback SMS template when enrollment prefix does not match student or employee.", false),

            // Device Agent x86 Runtime Rules
            ("DeviceAgent:PingIntervalSeconds", "Device Agent", "1800", "int", "Interval in seconds between device health checks.", false),
            ("DeviceAgent:ReconnectRetryLimit", "Device Agent", "20", "int", "Maximum reconnect attempts before triggering alert.", false),
            ("DeviceAgent:ReconnectDelaySeconds", "Device Agent", "120", "int", "Wait seconds between device reconnect attempts.", false),
            ("DeviceAgent:AutoClearDeviceLogsAfterVerifiedSync", "Device Agent", "false", "bool", "Keep false to preserve device logs safely; only clear if explicitly desired after verified upload.", false),
            ("DeviceAgent:DailyWindowStart", "Device Agent", "07:40", "string", "Daily active device listening start time (HH:mm).", false),
            ("DeviceAgent:DailyWindowEnd", "Device Agent", "20:00", "string", "Daily active device listening end time (HH:mm).", false),

            // Collection & Due Rules
            ("Collection:DailyAlertFlexShortValue", "Collection", "dailycollectionalert", "string", "FND_FLEX_VALUE short key for daily collection alerts.", false),
            ("Collection:MonthlyAlertFlexShortValue", "Collection", "monthlycollectionalert", "string", "FND_FLEX_VALUE short key for monthly collection alerts.", false),
            ("Collection:DailyEmailSubject", "Collection", "Daily Collection Report", "string", "Subject line for daily collection summary emails.", false),
            ("Collection:MonthlyEmailSubject", "Collection", "Monthly Collection Report", "string", "Subject line for monthly collection summary emails.", false),

            ("DueAlert:SuccessMarker", "Due Alerts", "Success!", "string", "ResponseMarker used to identify successful SMS delivery in BSS_DUE_SMS_HISTORY.", false),
            ("DueAlert:FlexValueSetShortName", "Due Alerts", "sma", "string", "FND_FLEX_VALUE_SETS short name containing SMS alert templates.", false),
            ("DueAlert:SingleMonthFirstFlexKey", "Due Alerts", "singlemonth1", "string", "Template flex short value for 1-month first due reminder.", false),
            ("DueAlert:SingleMonthSecondFlexKey", "Due Alerts", "singlemonth2", "string", "Template flex short value for 1-month follow-up reminder.", false),
            ("DueAlert:TwoMonthFlexKey", "Due Alerts", "studenttwomonth", "string", "Template flex short value for 2-month due reminder.", false),
            ("DueAlert:MoreThanTwoMonthFlexKey", "Due Alerts", "stdmorethantwomonth", "string", "Template flex short value for >2-month due reminder.", false),
            ("DueAlert:TriggerDaysAllTiers", "Due Alerts", "11", "string", "Comma-separated day(s) of month to send all-tier due reminders.", false),
            ("DueAlert:TriggerDaysSingleFirst", "Due Alerts", "14", "string", "Comma-separated day(s) of month for single-month first reminder.", false),
            ("DueAlert:TriggerDaysSingleFollowup", "Due Alerts", "17,24", "string", "Comma-separated day(s) of month for single-month follow-up reminder.", false),

            ("DueList:AlertFlexShortValue", "Due Report", "tutionfeedeulist", "string", "FND_FLEX_VALUE short key for tuition fee due list alerts.", false),
            ("DueList:EmailSubjectPrefix", "Due Report", "Tuition Fee Due List as of", "string", "Email subject prefix for due list CSV report emails.", false),
            ("DueList:CsvFileName", "Due Report", "DueList.csv", "string", "Attachment filename for exported tuition due list.", false),

            // System, Performance & Retention
            ("System:TimeZoneId", "System", "Asia/Dhaka", "string", "TimeZone used for dates, triggers, and schedules.", false),
            ("System:CacheTtlSeconds", "System", "60", "int", "In-memory cache TTL in seconds for configuration and lookup tables.", false),
            ("System:OutboxBatchSize", "System", "100", "int", "Number of queued outbox notifications processed per sweep.", false),
            ("System:OutboxMaxRetries", "System", "5", "int", "Max exponential backoff retry attempts for failed outbox items.", false),
            ("System:LogRetentionDays", "System", "90", "int", "Days to retain job execution and audit logs.", false)
        };

        var existingKeys = await _db.AutomationSettings
            .AsNoTracking()
            .Select(x => x.Key)
            .ToHashSetAsync(StringComparer.OrdinalIgnoreCase, ct);

        var now = DateTime.UtcNow;
        var toAdd = defaults
            .Where(d => !existingKeys.Contains(d.Key))
            .Select(d => new Domain.Entities.AutomationSetting
            {
                Key = d.Key,
                Category = d.Category,
                Value = d.Value,
                DataType = d.DataType,
                Description = d.Description,
                IsSensitive = d.IsSensitive,
                UpdatedAt = now,
                UpdatedBy = "seed"
            })
            .ToList();

        if (toAdd.Count > 0)
        {
            _db.AutomationSettings.AddRange(toAdd);
            await _db.SaveChangesAsync(ct);
            _logger.LogInformation("Seeded {Count} default automation settings into auto.SystemSettings.", toAdd.Count);
        }
    }

    private async Task SeedDefaultSchedulesAsync(CancellationToken ct)
    {
        var defaults = new[]
        {
            new Domain.Entities.JobScheduleConfig
            {
                JobKey = "attendance-reconciliation",
                DisplayName = "Attendance Shift Reconciliation",
                ServiceShortName = "attendancedataprocess",
                CronExpression = "*/15 * * * *",
                TriggerDaysCsv = null,
                RunOnMonthEnd = false,
                IsEnabled = true,
                TimeZoneId = "Asia/Dhaka",
                UpdatedAt = DateTime.UtcNow
            },
            new Domain.Entities.JobScheduleConfig
            {
                JobKey = "daily-collection",
                DisplayName = "Daily Collection Alert",
                ServiceShortName = "dailymonthlycollection",
                CronExpression = "0 21 * * *",
                TriggerDaysCsv = null,
                RunOnMonthEnd = false,
                IsEnabled = true,
                TimeZoneId = "Asia/Dhaka",
                UpdatedAt = DateTime.UtcNow
            },
            new Domain.Entities.JobScheduleConfig
            {
                JobKey = "monthly-collection",
                DisplayName = "Monthly Collection Alert (Month-End)",
                ServiceShortName = "dailymonthlycollection",
                CronExpression = "30 21 28-31 * *",
                TriggerDaysCsv = null,
                RunOnMonthEnd = true,
                IsEnabled = true,
                TimeZoneId = "Asia/Dhaka",
                UpdatedAt = DateTime.UtcNow
            },
            new Domain.Entities.JobScheduleConfig
            {
                JobKey = "due-sms-alert",
                DisplayName = "Tuition Due SMS Engine",
                ServiceShortName = "deusms",
                CronExpression = "0 10 * * *",
                TriggerDaysCsv = "11,14,17,24",
                RunOnMonthEnd = false,
                IsEnabled = true,
                TimeZoneId = "Asia/Dhaka",
                UpdatedAt = DateTime.UtcNow
            },
            new Domain.Entities.JobScheduleConfig
            {
                JobKey = "tuition-due-list",
                DisplayName = "Tuition Due CSV Report & Email",
                ServiceShortName = "tutuionfee",
                CronExpression = "0 18 * * *",
                TriggerDaysCsv = "16",
                RunOnMonthEnd = true,
                IsEnabled = true,
                TimeZoneId = "Asia/Dhaka",
                UpdatedAt = DateTime.UtcNow
            },
            new Domain.Entities.JobScheduleConfig
            {
                JobKey = "outbox-processor",
                DisplayName = "Notification Outbox Dispatcher",
                ServiceShortName = "AAttS",
                CronExpression = "* * * * *",
                TriggerDaysCsv = null,
                RunOnMonthEnd = false,
                IsEnabled = true,
                TimeZoneId = "Asia/Dhaka",
                UpdatedAt = DateTime.UtcNow
            }
        };

        var existingKeys = await _db.JobScheduleConfigs
            .AsNoTracking()
            .Select(x => x.JobKey)
            .ToHashSetAsync(StringComparer.OrdinalIgnoreCase, ct);

        var toAdd = defaults.Where(d => !existingKeys.Contains(d.JobKey)).ToList();
        if (toAdd.Count > 0)
        {
            _db.JobScheduleConfigs.AddRange(toAdd);
            await _db.SaveChangesAsync(ct);
            _logger.LogInformation("Seeded {Count} default Hangfire job schedules into auto.JobScheduleConfigs.", toAdd.Count);
        }
    }
}
