using BSS.Domain.Enums;

namespace BSS.Domain.Models;

public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    long TotalCount,
    int TotalPages);

public sealed record PunchEventDto(
    int MachineNumber,
    int EnrollmentNumber,
    int VerifyMethod,
    int InOutMode,
    DateTime PunchDate,
    TimeSpan PunchTime,
    int WorkCode,
    string Source = "ZKTeco");

public sealed record PunchBatchRequest(IReadOnlyList<PunchEventDto> Punches);

public sealed record PunchBatchResponse(
    int ReceivedCount,
    int InsertedCount,
    int DuplicateCount,
    int QueuedSmsCount);

public sealed record DeviceRuntimeConfigDto(
    int DeviceId,
    string DeviceName,
    string DeviceIp,
    string DevicePort,
    string? DeviceMachineNumber,
    bool Status,
    int PingIntervalSeconds,
    int ReconnectRetryLimit,
    int ReconnectDelaySeconds,
    bool AutoClearDeviceLogsAfterVerifiedSync,
    string DailyWindowStart,
    string DailyWindowEnd);

public sealed record ReconciliationRequest(
    DateTime? FromDate,
    DateTime? ToDate,
    bool IncludeStudents = false,
    bool ForceReprocess = false);

public sealed record ReconciliationResult(
    int UnsyncedPunchesRead,
    int EmployeeRowsUpserted,
    int PunchesMarkedSynced,
    int SkippedUnmapped,
    int FailedCount,
    string Message);

public sealed record CollectionLineDto(
    string ReceiveTypeId,
    string ReceiveTypeName,
    decimal BillAmount,
    decimal DiscountAmount,
    decimal NetReceived,
    int TransactionCount);

public sealed record CollectionSummaryDto(
    string ReportType,
    string PeriodLabel,
    decimal TotalBillAmount,
    decimal TotalDiscountAmount,
    decimal TotalNetReceived,
    int TotalBillCount,
    int UniqueStudentCount,
    IReadOnlyList<CollectionLineDto> Breakdown);

public sealed record CollectionDispatchResult(
    bool Executed,
    string Status,
    string Message,
    CollectionSummaryDto? Summary,
    bool EmailDispatched,
    bool SmsDispatched);

public sealed record DueStudentRowDto(
    string StudentId,
    string StudentName,
    string Mobile,
    decimal BillAmount,
    string ClassName,
    string LastPaidMonth,
    string DueMonthName,
    int DueMonths,
    int? ClassId = null,
    int? SectionId = null,
    string? SectionName = null,
    string? CampusName = null,
    decimal TotalDue = 0);

public sealed record DueAlertDispatchRequest(
    DueTier? OverrideTier = null,
    bool ForceResendToday = false,
    bool RetryFailedOnly = false);

public sealed record DueAlertDispatchResult(
    bool Executed,
    string Status,
    string Message,
    int TotalTargeted,
    int SentCount,
    int SkippedAlreadySent,
    int FailedCount,
    bool DryRun);

public sealed record ClassWiseDueSummaryDto(
    string ClassName,
    int StudentCount,
    int TotalDueMonths,
    decimal TotalDueAmount);

public sealed record DueListReportDto(
    int SessionId,
    string SessionName,
    DateTime GeneratedAt,
    int TotalStudents,
    decimal GrandTotalDue,
    IReadOnlyList<ClassWiseDueSummaryDto> ClassSummaries,
    IReadOnlyList<DueStudentRowDto> Students);

public sealed record DueListDispatchResult(
    bool Executed,
    string Status,
    string Message,
    int TotalStudents,
    decimal GrandTotalDue,
    bool EmailDispatched);

public sealed record SmsSendRequest(
    string RecipientNumber,
    string Message,
    string Subject,
    string ReferenceId,
    string IdempotencyKey,
    bool BypassDryRun = false);

public sealed record SmsSendResult(
    bool Success,
    bool IsDryRun,
    string? MessageId,
    string? ResponseMessage,
    int? ErrorCode,
    string? GatewayUsed);

public sealed record EmailSendRequest(
    IReadOnlyList<string> To,
    IReadOnlyList<string> Cc,
    string Subject,
    string HtmlBody,
    int? PrimaryEmailSettingId = null,
    int? BackupEmailSettingId = null,
    IReadOnlyList<EmailAttachmentDto>? Attachments = null,
    bool BypassDryRun = false);

public sealed record EmailAttachmentDto(
    string FileName,
    byte[] Content,
    string ContentType);

public sealed record EmailSendResult(
    bool Success,
    bool UsedBackup,
    bool IsDryRun,
    string? ErrorMessage,
    string? SenderEmailUsed = null);

public sealed record SendTestNotificationRequest(
    bool SendSms,
    bool SendEmail,
    string? SmsRecipient = null,
    string? SmsMessage = null,
    string? EmailRecipient = null,
    string? EmailSubject = null,
    string? EmailHtmlBody = null,
    int? EmailSettingId = null,
    bool UseActualData = false,
    bool SimulateOnly = false);

public sealed record SingleTestNotificationResult(
    SmsSendResult? SmsResult,
    EmailSendResult? EmailResult,
    string? SmsTargetUsed,
    string? EmailTargetUsed,
    string? ErrorMessage = null,
    string? SmsTextSent = null,
    string? EmailSubjectSent = null,
    int? AttachmentBytes = null);

public sealed record DashboardSummaryDto(
    long TotalRawPunches,
    long UnsyncedPunchesCount,
    long TodayRawPunches,
    long TodayEmployeeAttendanceCount,
    int ActiveDevicesCount,
    int TotalDevicesCount,
    long TodaySmsSentCount,
    long PendingOutboxCount,
    long FailedOutboxCount,
    bool IsDryRunMode,
    string? ActivePeriodName,
    string? ActiveSessionName,
    IReadOnlyList<JobScheduleDto> Schedules,
    IReadOnlyList<JobExecutionDto> RecentExecutions);

public sealed record ServiceSettingDto(
    int ServiceId,
    string ServiceName,
    string ServiceShortName,
    int EmailId,
    int? AlternativeEmailId,
    bool Status,
    DateTime? UpdatedDate);

public sealed record EmailSettingDto(
    int EmailId,
    string EmailName,
    string EmailShortName,
    bool HasSmtpPassword,
    bool Status,
    DateTime? UpdateDate);

public sealed record UpdateEmailSettingRequest(
    string EmailName,
    string EmailShortName,
    string? NewSmtpPassword,
    bool Status);

public sealed record SystemSettingDto(
    string Key,
    string Category,
    string Value,
    string DataType,
    string Description,
    bool IsSensitive,
    DateTime UpdatedAt,
    string UpdatedBy);

public sealed record UpdateSystemSettingsRequest(
    IReadOnlyList<SystemSettingUpdateItem> Items);

public sealed record SystemSettingUpdateItem(
    string Key,
    string Value);

public sealed record JobScheduleDto(
    string JobKey,
    string DisplayName,
    string ServiceShortName,
    string CronExpression,
    string? TriggerDaysCsv,
    bool RunOnMonthEnd,
    bool IsEnabled,
    string TimeZoneId,
    DateTime? LastRunAt,
    string? LastStatus,
    string? LastSummary);

public sealed record UpdateJobScheduleRequest(
    string CronExpression,
    string? TriggerDaysCsv,
    bool RunOnMonthEnd,
    bool IsEnabled,
    string TimeZoneId);

public sealed record JobExecutionDto(
    long ExecutionId,
    string JobKey,
    string TriggerSource,
    string Status,
    DateTime StartedAt,
    DateTime? CompletedAt,
    int TotalProcessed,
    int SuccessCount,
    int FailedCount,
    int SkippedCount,
    string? ErrorDetails,
    string? SummaryJson);

public sealed record RawPunchDto(
    int AttendaceId,
    int EnrollmentNumber,
    int MachineNumber,
    int VerifyMethod,
    DateTime PunchDate,
    TimeSpan PunchTime,
    bool? SyncStatus);

public sealed record EmployeeAttendanceDto(
    int EmpHeaderId,
    string? EmpId,
    string? EmployeeName,
    DateTime PunchDate,
    string? StartTime,
    string? EndTime,
    string? InTime,
    string? OutTime,
    int? TimeLate,
    int? EarlyLeave,
    int? DeviceNumber,
    string? Mobile,
    string? SyncStatus);

public sealed record DueSmsHistoryDto(
    int DueSmsHistoryId,
    string StudentId,
    string? StudentName,
    string? MobileNumber,
    decimal BillAmount,
    string? ClassName,
    string LastPaidMonth,
    int DueType,
    DateTime SmsSendingDate,
    string? MessageId,
    string? ResponseMessage,
    bool? IsError,
    int? ErrorCode);

public sealed record OutboxItemDto(
    long OutboxId,
    string Channel,
    string Recipient,
    string? Subject,
    string Body,
    string Status,
    int RetryCount,
    int MaxRetries,
    string? LastError,
    DateTime CreatedAt,
    DateTime? ProcessedAt);

public sealed record AuditTrailDto(
    long AuditId,
    string Actor,
    string Action,
    string EntityName,
    string EntityKey,
    string? OldValueJson,
    string? NewValueJson,
    DateTime CreatedAt);

public sealed record TemplateDto(
    int FlexValueId,
    string FlexValue,
    string? FlexShortValue,
    string? CategoryCode,
    string? TemplateText);

public sealed record UpdateTemplateRequest(
    string TemplateText);

public sealed record UpsertDeviceRequest(
    string DeviceName,
    string DeviceIp,
    string DevicePort,
    string DeviceSerial,
    string? DeviceMachineNumber,
    string? DeviceProductCode,
    bool Status);

public sealed record LoginRequest(string Username, string Password);
public sealed record LoginResponse(string Token, string Username, string Role, DateTime ExpiresAt);
