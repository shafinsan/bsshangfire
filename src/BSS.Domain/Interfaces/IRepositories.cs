using BSS.Domain.Entities;
using BSS.Domain.Enums;
using BSS.Domain.Models;

namespace BSS.Domain.Interfaces;

public interface IDbInitializer
{
    Task EnsureAutomationSchemaAndSeedAsync(CancellationToken ct = default);
}

public interface ISettingsRepository
{
    Task<IReadOnlyList<AutomationSetting>> GetAllSystemSettingsAsync(CancellationToken ct = default);
    Task<AutomationSetting?> GetSystemSettingAsync(string key, CancellationToken ct = default);
    Task UpsertSystemSettingsAsync(IEnumerable<SystemSettingUpdateItem> items, string actor, CancellationToken ct = default);

    Task<IReadOnlyList<BssServiceSetting>> GetServiceSettingsAsync(CancellationToken ct = default);
    Task<BssServiceSetting?> GetServiceByShortNameAsync(string shortName, CancellationToken ct = default);
    Task<bool> ToggleServiceStatusAsync(int serviceId, bool enabled, string actor, CancellationToken ct = default);

    Task<IReadOnlyList<BssEmailSetting>> GetEmailSettingsAsync(CancellationToken ct = default);
    Task<BssEmailSetting?> GetEmailSettingByIdAsync(int emailId, CancellationToken ct = default);
    Task<BssEmailSetting> UpsertEmailSettingAsync(int? emailId, UpdateEmailSettingRequest request, string actor, CancellationToken ct = default);

    Task<IReadOnlyList<JobScheduleConfig>> GetJobSchedulesAsync(CancellationToken ct = default);
    Task<JobScheduleConfig?> GetJobScheduleAsync(string jobKey, CancellationToken ct = default);
    Task<JobScheduleConfig?> UpdateJobScheduleAsync(string jobKey, UpdateJobScheduleRequest request, string actor, CancellationToken ct = default);
    Task UpdateJobLastRunAsync(string jobKey, string status, string? summary, CancellationToken ct = default);

    Task<IReadOnlyList<TemplateDto>> GetTemplatesAsync(string valueSetShortName, CancellationToken ct = default);
    Task<bool> UpdateTemplateAsync(int flexValueId, string templateText, string actor, CancellationToken ct = default);

    Task<PagedResult<AuditTrailDto>> GetAuditTrailsAsync(int page, int pageSize, CancellationToken ct = default);
}

public interface IDeviceRepository
{
    Task<IReadOnlyList<BssAttendanceDevice>> GetAllDevicesAsync(bool activeOnly = false, CancellationToken ct = default);
    Task<BssAttendanceDevice?> GetByIdAsync(int deviceId, CancellationToken ct = default);
    Task<BssAttendanceDevice> UpsertDeviceAsync(int? deviceId, UpsertDeviceRequest request, string actor, CancellationToken ct = default);
    Task UpdateLastSyncedAsync(int deviceId, DateTime syncedAt, CancellationToken ct = default);
}

public interface IAttendanceRepository
{
    Task<(int Inserted, int Duplicates)> BulkInsertPunchesIdempotentAsync(IReadOnlyList<PunchEventDto> punches, CancellationToken ct = default);
    Task<PagedResult<RawPunchDto>> GetRawPunchesAsync(DateTime? fromDate, DateTime? toDate, int? enrollmentNumber, bool? syncStatus, int page, int pageSize, CancellationToken ct = default);
    Task<PagedResult<EmployeeAttendanceDto>> GetEmployeeAttendanceAsync(DateTime? fromDate, DateTime? toDate, string? empIdSearch, int page, int pageSize, CancellationToken ct = default);
    Task<IReadOnlyList<BssAttendanceZk>> GetUnsyncedPunchesAsync(DateTime fromDate, DateTime toDate, string enrollmentPrefix, int batchSize, CancellationToken ct = default);
    Task<IReadOnlyList<HrEmployee>> GetActiveEmployeesAsync(CancellationToken ct = default);
    Task<IReadOnlyList<HrShift>> GetActiveShiftsAsync(CancellationToken ct = default);
    Task<IReadOnlyList<HrEmployeeShift>> GetActiveEmployeeShiftsAsync(CancellationToken ct = default);
    Task<IReadOnlyList<HrExcepShift>> GetActiveExceptionShiftsAsync(CancellationToken ct = default);
    Task<int> UpsertEmployeeAttendanceAndMarkSyncedAsync(
        IReadOnlyList<BssAttendanceEmployee> processedRows,
        IReadOnlyList<int> zkAttendanceIds,
        CancellationToken ct = default);

    Task<PersonContactInfo?> FindPersonContactByEnrollmentAsync(string enrollmentNumber, string studentPrefix, string employeePrefix, CancellationToken ct = default);
    Task<bool> HasDailyPunchSmsBeenSentAsync(string enrollmentNumber, DateTime date, int maxDailyCount, CancellationToken ct = default);
    Task LogPunchSmsHistoryAsync(BssSmsHistory history, CancellationToken ct = default);
    Task<(long TotalRaw, long UnsyncedRaw, long TodayRaw, long TodayEmployee)> GetAttendanceCountsAsync(DateTime today, CancellationToken ct = default);
}

public sealed record PersonContactInfo(
    string EnrollmentNumber,
    string PersonType,
    string Name,
    string Mobile,
    string? Email);

public interface ICollectionRepository
{
    Task<IReadOnlyList<RawCollectionRow>> ExecuteDailyCollectionSpAsync(DateTime start, DateTime end, CancellationToken ct = default);
    Task<IReadOnlyList<RawCollectionRow>> ExecuteMonthlyCollectionSpAsync(DateTime firstDay, DateTime lastDay, CancellationToken ct = default);
    Task<RecipientResolutionResult> ResolveAlertRecipientsAsync(string flexShortValue, bool emailOnly, bool smsOnly, int? targetDayOfMonth = null, CancellationToken ct = default);
}

public sealed record RawCollectionRow(
    string ReceiveTypeId,
    string ReceiveTypeName,
    decimal BillAmount,
    decimal DiscountAmount,
    int StuHeaderId);

public sealed record RecipientResolutionResult(
    IReadOnlyList<string> Emails,
    IReadOnlyList<string> Mobiles,
    string? MessageTemplate);

public interface IDueRepository
{
    Task<FndPeriod?> GetActivePeriodAsync(CancellationToken ct = default);
    Task<FndPeriod?> GetNextPeriodAsync(string lastPaidMonthName, CancellationToken ct = default);
    Task<BssSession?> GetActiveSessionAsync(CancellationToken ct = default);
    Task<IReadOnlyList<DueStudentRowDto>> ExecuteAllMonthDueSpAsync(int sessionId, CancellationToken ct = default);
    Task<IReadOnlyList<DueStudentRowDto>> ExecuteSingleMonthDueSpAsync(CancellationToken ct = default);
    Task<IReadOnlyList<DueStudentRowDto>> ExecuteFullDueListSpAsync(int sessionId, CancellationToken ct = default);
    Task<IReadOnlyDictionary<string, string>> GetCampusNamesByStudentIdsAsync(IReadOnlyCollection<string> studentIds, CancellationToken ct = default);
    Task<IReadOnlySet<string>> GetSucceededDueStudentIdsForDateAsync(DateTime date, DueTier tier, string successMarker, CancellationToken ct = default);
    Task<IReadOnlyList<BssDueSmsHistory>> GetFailedDueSmsHistoryForDateAsync(DateTime date, string successMarker, CancellationToken ct = default);
    Task<PagedResult<DueSmsHistoryDto>> GetDueSmsHistoryAsync(DateTime? date, bool? onlyErrors, string? studentSearch, int page, int pageSize, CancellationToken ct = default);
    Task SaveDueSmsHistoryAsync(BssDueSmsHistory history, CancellationToken ct = default);
    Task<BssSmsGatewaySetup?> GetActiveSmsGatewayAsync(CancellationToken ct = default);
    Task<long> GetTodaySmsSentCountAsync(DateTime today, CancellationToken ct = default);
}

public interface IOutboxRepository
{
    Task<long> EnqueueAsync(NotificationOutbox item, CancellationToken ct = default);
    Task<IReadOnlyList<NotificationOutbox>> DequeuePendingBatchAsync(int batchSize, DateTime utcNow, CancellationToken ct = default);
    Task MarkCompletedAsync(long outboxId, OutboxStatus status, string? lastError, DateTime? nextRetryAt, CancellationToken ct = default);
    Task<PagedResult<OutboxItemDto>> GetOutboxItemsAsync(OutboxStatus? status, int page, int pageSize, CancellationToken ct = default);
    Task<(long Pending, long Failed)> GetOutboxCountsAsync(CancellationToken ct = default);

    Task<bool> HasSucceededJobExecutionAsync(string idempotencyKey, CancellationToken ct = default);
    Task<long> StartJobExecutionAsync(JobExecutionLog log, CancellationToken ct = default);
    Task CompleteJobExecutionAsync(long executionId, JobExecutionStatus status, int total, int success, int failed, int skipped, string? summaryJson, string? errorDetails, CancellationToken ct = default);
    Task<PagedResult<JobExecutionDto>> GetJobExecutionsAsync(string? jobKey, int page, int pageSize, CancellationToken ct = default);
}
