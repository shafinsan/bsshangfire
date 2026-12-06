using BSS.Domain.Entities;
using BSS.Domain.Enums;
using BSS.Domain.Models;

namespace BSS.Domain.Interfaces;

public interface ISettingsService
{
    Task<IReadOnlyList<SystemSettingDto>> GetSystemSettingsAsync(CancellationToken ct = default);
    Task<string> GetSettingValueAsync(string key, string fallback = "", CancellationToken ct = default);
    Task<int> GetIntSettingAsync(string key, int fallback, CancellationToken ct = default);
    Task<bool> GetBoolSettingAsync(string key, bool fallback, CancellationToken ct = default);
    Task UpdateSystemSettingsAsync(UpdateSystemSettingsRequest request, string actor, CancellationToken ct = default);

    Task<IReadOnlyList<ServiceSettingDto>> GetServiceSettingsAsync(CancellationToken ct = default);
    Task<bool> IsServiceActiveAsync(string serviceShortName, CancellationToken ct = default);
    Task<BssServiceSetting?> GetServiceSettingByShortNameAsync(string serviceShortName, CancellationToken ct = default);
    Task<bool> ToggleServiceStatusAsync(int serviceId, bool enabled, string actor, CancellationToken ct = default);

    Task<IReadOnlyList<EmailSettingDto>> GetEmailSettingsAsync(CancellationToken ct = default);
    Task<EmailSettingDto> UpsertEmailSettingAsync(int? emailId, UpdateEmailSettingRequest request, string actor, CancellationToken ct = default);

    Task<IReadOnlyList<JobScheduleDto>> GetJobSchedulesAsync(CancellationToken ct = default);
    Task<JobScheduleDto?> UpdateJobScheduleAsync(string jobKey, UpdateJobScheduleRequest request, string actor, CancellationToken ct = default);

    Task<IReadOnlyList<TemplateDto>> GetTemplatesAsync(string? valueSetShortName = null, CancellationToken ct = default);
    Task<bool> UpdateTemplateAsync(int flexValueId, string templateText, string actor, CancellationToken ct = default);

    Task<PagedResult<AuditTrailDto>> GetAuditTrailsAsync(int page, int pageSize, CancellationToken ct = default);
}

public interface IDeviceManagementService
{
    Task<IReadOnlyList<DeviceRuntimeConfigDto>> GetDevicesWithRuntimeConfigAsync(bool activeOnly = false, CancellationToken ct = default);
    Task<DeviceRuntimeConfigDto> UpsertDeviceAsync(int? deviceId, UpsertDeviceRequest request, string actor, CancellationToken ct = default);
    Task MarkDeviceSyncedAsync(int deviceId, CancellationToken ct = default);
}

public interface IAttendanceIngestionService
{
    Task<PunchBatchResponse> IngestBatchAsync(PunchBatchRequest request, CancellationToken ct = default);
    Task<PagedResult<RawPunchDto>> GetRawPunchesAsync(DateTime? fromDate, DateTime? toDate, int? enrollmentNumber, bool? syncStatus, int page, int pageSize, CancellationToken ct = default);
    Task<PagedResult<EmployeeAttendanceDto>> GetEmployeeAttendanceAsync(DateTime? fromDate, DateTime? toDate, string? empIdSearch, int page, int pageSize, CancellationToken ct = default);
}

public interface IAttendanceReconciliationService
{
    Task<ReconciliationResult> ReconcileAsync(ReconciliationRequest request, string triggerSource = "Scheduler", CancellationToken ct = default);
}

public interface ICollectionReportService
{
    Task<CollectionSummaryDto> PreviewDailyAsync(DateTime date, CancellationToken ct = default);
    Task<CollectionSummaryDto> PreviewMonthlyAsync(int year, int month, CancellationToken ct = default);
    Task<CollectionDispatchResult> RunDailyAndNotifyAsync(DateTime date, bool force = false, string triggerSource = "Scheduler", CancellationToken ct = default);
    Task<CollectionDispatchResult> RunMonthlyAndNotifyAsync(int year, int month, bool force = false, string triggerSource = "Scheduler", CancellationToken ct = default);
}

public interface IDueAlertService
{
    Task<DueListReportDto> PreviewDueListByTierAsync(DueTier tier, CancellationToken ct = default);
    Task<DueAlertDispatchResult> RunDueAlertAsync(DueAlertDispatchRequest request, string triggerSource = "Scheduler", CancellationToken ct = default);
    Task<PagedResult<DueSmsHistoryDto>> GetDueSmsHistoryAsync(DateTime? date, bool? onlyErrors, string? studentSearch, int page, int pageSize, CancellationToken ct = default);
}

public interface IDueListReportService
{
    Task<DueListReportDto> GenerateReportAsync(CancellationToken ct = default);
    Task<byte[]> ExportCsvAsync(CancellationToken ct = default);
    Task<DueListDispatchResult> RunAndEmailReportAsync(bool force = false, string triggerSource = "Scheduler", CancellationToken ct = default);
}

public interface ISmsGatewayStrategy
{
    bool CanHandle(BssSmsGatewaySetup gateway);
    string ProviderName { get; }
    Task<SmsSendResult> SendAsync(BssSmsGatewaySetup gateway, string recipient, string message, CancellationToken ct = default);
}

public interface ISmsNotificationService
{
    Task<SmsSendResult> SendSmsAsync(SmsSendRequest request, CancellationToken ct = default);
}

public interface IEmailService
{
    Task<EmailSendResult> SendEmailAsync(EmailSendRequest request, CancellationToken ct = default);
}

public interface ICsvExportService
{
    byte[] BuildDueListCsv(IReadOnlyList<DueStudentRowDto> rows);
}

public interface ITemplateRenderer
{
    string Render(string template, params object?[] args);
    string RenderNamed(string template, IReadOnlyDictionary<string, string?> values);
}

public interface IDashboardService
{
    Task<DashboardSummaryDto> GetSummaryAsync(CancellationToken ct = default);
}

public interface IOutboxProcessorService
{
    Task<int> ProcessPendingBatchAsync(CancellationToken ct = default);
    Task<PagedResult<OutboxItemDto>> GetOutboxItemsAsync(OutboxStatus? status, int page, int pageSize, CancellationToken ct = default);
    Task<bool> RetryOutboxItemAsync(long outboxId, CancellationToken ct = default);
}

public interface IJobSchedulerSync
{
    Task SyncAllRecurringJobsAsync(CancellationToken ct = default);
    Task<string> TriggerJobNowAsync(string jobKey, CancellationToken ct = default);
}

public interface INotificationTestService
{
    Task<SingleTestNotificationResult> SendSingleTestAsync(SendTestNotificationRequest request, string actor, CancellationToken ct = default);
}
