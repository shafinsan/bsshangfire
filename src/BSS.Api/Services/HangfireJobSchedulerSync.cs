using BSS.Business.Services;
using BSS.Domain.Interfaces;
using BSS.Domain.Models;
using Hangfire;

namespace BSS.Api.Services;

public class HangfireJobSchedulerSync : IJobSchedulerSync
{
    private readonly ISettingsRepository _settingsRepo;
    private readonly ISettingsService _settings;
    private readonly IRecurringJobManager _recurringJobs;
    private readonly IBackgroundJobClient _backgroundJobs;
    private readonly ILogger<HangfireJobSchedulerSync> _logger;

    public HangfireJobSchedulerSync(
        ISettingsRepository settingsRepo,
        ISettingsService settings,
        IRecurringJobManager recurringJobs,
        IBackgroundJobClient backgroundJobs,
        ILogger<HangfireJobSchedulerSync> logger)
    {
        _settingsRepo = settingsRepo;
        _settings = settings;
        _recurringJobs = recurringJobs;
        _backgroundJobs = backgroundJobs;
        _logger = logger;
    }

    public async Task SyncAllRecurringJobsAsync(CancellationToken ct = default)
    {
        var schedules = await _settingsRepo.GetJobSchedulesAsync(ct);

        foreach (var s in schedules)
        {
            if (!s.IsEnabled)
            {
                _recurringJobs.RemoveIfExists(s.JobKey);
                continue;
            }

            var tz = TimeZoneHelper.ResolveTimeZone(s.TimeZoneId);
            var options = new RecurringJobOptions { TimeZone = tz };

            switch (s.JobKey)
            {
                case "attendance-reconciliation":
                    _recurringJobs.AddOrUpdate<IAttendanceReconciliationService>(
                        s.JobKey,
                        svc => svc.ReconcileAsync(new ReconciliationRequest(null, null, false, false), "Scheduler", CancellationToken.None),
                        s.CronExpression,
                        options);
                    break;
                case "daily-collection":
                    _recurringJobs.AddOrUpdate<HangfireJobRunner>(
                        s.JobKey,
                        r => r.RunDailyCollectionAsync(CancellationToken.None),
                        s.CronExpression,
                        options);
                    break;
                case "monthly-collection":
                    _recurringJobs.AddOrUpdate<HangfireJobRunner>(
                        s.JobKey,
                        r => r.RunMonthlyCollectionAsync(CancellationToken.None),
                        s.CronExpression,
                        options);
                    break;
                case "due-sms-alert":
                    _recurringJobs.AddOrUpdate<IDueAlertService>(
                        s.JobKey,
                        svc => svc.RunDueAlertAsync(new DueAlertDispatchRequest(null, false, false), "Scheduler", CancellationToken.None),
                        s.CronExpression,
                        options);
                    break;
                case "tuition-due-list":
                    _recurringJobs.AddOrUpdate<IDueListReportService>(
                        s.JobKey,
                        svc => svc.RunAndEmailReportAsync(false, "Scheduler", CancellationToken.None),
                        s.CronExpression,
                        options);
                    break;
                case "outbox-processor":
                    _recurringJobs.AddOrUpdate<IOutboxProcessorService>(
                        s.JobKey,
                        svc => svc.ProcessPendingBatchAsync(CancellationToken.None),
                        s.CronExpression,
                        options);
                    break;
            }
        }

        _logger.LogInformation("Synchronized {Count} Hangfire recurring jobs from auto.JobScheduleConfigs.", schedules.Count);
    }

    public Task<string> TriggerJobNowAsync(string jobKey, CancellationToken ct = default)
    {
        string jobId = jobKey switch
        {
            "attendance-reconciliation" => _backgroundJobs.Enqueue<IAttendanceReconciliationService>(
                svc => svc.ReconcileAsync(new ReconciliationRequest(null, null, false, false), "ManualTrigger", CancellationToken.None)),
            "daily-collection" => _backgroundJobs.Enqueue<HangfireJobRunner>(
                r => r.RunDailyCollectionManualAsync(CancellationToken.None)),
            "monthly-collection" => _backgroundJobs.Enqueue<HangfireJobRunner>(
                r => r.RunMonthlyCollectionManualAsync(CancellationToken.None)),
            "due-sms-alert" => _backgroundJobs.Enqueue<IDueAlertService>(
                svc => svc.RunDueAlertAsync(new DueAlertDispatchRequest(null, false, false), "ManualTrigger", CancellationToken.None)),
            "tuition-due-list" => _backgroundJobs.Enqueue<IDueListReportService>(
                svc => svc.RunAndEmailReportAsync(true, "ManualTrigger", CancellationToken.None)),
            "outbox-processor" => _backgroundJobs.Enqueue<IOutboxProcessorService>(
                svc => svc.ProcessPendingBatchAsync(CancellationToken.None)),
            _ => throw new ArgumentException($"Unknown job key '{jobKey}'.", nameof(jobKey))
        };

        return Task.FromResult(jobId);
    }
}

public class HangfireJobRunner
{
    private readonly ICollectionReportService _collectionService;
    private readonly ISettingsService _settings;

    public HangfireJobRunner(ICollectionReportService collectionService, ISettingsService settings)
    {
        _collectionService = collectionService;
        _settings = settings;
    }

    public async Task RunDailyCollectionAsync(CancellationToken ct)
    {
        var nowLocal = await TimeZoneHelper.GetNowInConfiguredZoneAsync(_settings, ct);
        await _collectionService.RunDailyAndNotifyAsync(nowLocal.Date, force: false, "Scheduler", ct);
    }

    public async Task RunMonthlyCollectionAsync(CancellationToken ct)
    {
        var nowLocal = await TimeZoneHelper.GetNowInConfiguredZoneAsync(_settings, ct);
        await _collectionService.RunMonthlyAndNotifyAsync(nowLocal.Year, nowLocal.Month, force: false, "Scheduler", ct);
    }

    public async Task RunDailyCollectionManualAsync(CancellationToken ct)
    {
        var nowLocal = await TimeZoneHelper.GetNowInConfiguredZoneAsync(_settings, ct);
        await _collectionService.RunDailyAndNotifyAsync(nowLocal.Date, force: true, "ManualTrigger", ct);
    }

    public async Task RunMonthlyCollectionManualAsync(CancellationToken ct)
    {
        var nowLocal = await TimeZoneHelper.GetNowInConfiguredZoneAsync(_settings, ct);
        await _collectionService.RunMonthlyAndNotifyAsync(nowLocal.Year, nowLocal.Month, force: true, "ManualTrigger", ct);
    }
}
