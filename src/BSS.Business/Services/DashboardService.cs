using BSS.Domain.Interfaces;
using BSS.Domain.Models;
using BSS.Domain.Options;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace BSS.Business.Services;

public class DashboardService : IDashboardService
{
    public const string SummaryCacheKey = "bss:dashboard:summary";
    private static readonly SemaphoreSlim _summaryLock = new(1, 1);

    private readonly IAttendanceRepository _attendanceRepo;
    private readonly IDeviceRepository _deviceRepo;
    private readonly IDueRepository _dueRepo;
    private readonly IOutboxRepository _outboxRepo;
    private readonly ISettingsService _settings;
    private readonly IMemoryCache _cache;
    private readonly ScaleOptions _scale;

    public DashboardService(
        IAttendanceRepository attendanceRepo,
        IDeviceRepository deviceRepo,
        IDueRepository dueRepo,
        IOutboxRepository outboxRepo,
        ISettingsService settings,
        IMemoryCache cache,
        IOptions<ScaleOptions> scale)
    {
        _attendanceRepo = attendanceRepo;
        _deviceRepo = deviceRepo;
        _dueRepo = dueRepo;
        _outboxRepo = outboxRepo;
        _settings = settings;
        _cache = cache;
        _scale = scale.Value;
    }

    public async Task<DashboardSummaryDto> GetSummaryAsync(CancellationToken ct = default)
    {
        if (_scale.DashboardCacheSeconds > 0 && _cache.TryGetValue(SummaryCacheKey, out DashboardSummaryDto? cached) && cached != null)
            return cached;

        await _summaryLock.WaitAsync(ct);
        try
        {
            if (_scale.DashboardCacheSeconds > 0 && _cache.TryGetValue(SummaryCacheKey, out cached) && cached != null)
                return cached;

            var summary = await ComputeSummaryAsync(ct);
            if (_scale.DashboardCacheSeconds > 0)
            {
                _cache.Set(SummaryCacheKey, summary, TimeSpan.FromSeconds(_scale.DashboardCacheSeconds));
            }
            return summary;
        }
        finally
        {
            _summaryLock.Release();
        }
    }

    private async Task<DashboardSummaryDto> ComputeSummaryAsync(CancellationToken ct)
    {
        var nowLocal = await TimeZoneHelper.GetNowInConfiguredZoneAsync(_settings, ct);
        var today = nowLocal.Date;

        var (totalRaw, unsyncedRaw, todayRaw, todayEmp) = await _attendanceRepo.GetAttendanceCountsAsync(today, ct);
        var devices = await _deviceRepo.GetAllDevicesAsync(false, ct);
        var todaySms = await _dueRepo.GetTodaySmsSentCountAsync(today, ct);
        var (pendingOutbox, failedOutbox) = await _outboxRepo.GetOutboxCountsAsync(ct);
        var dryRun = await _settings.GetBoolSettingAsync("Notifications:DryRunMode", true, ct);
        var period = await _dueRepo.GetActivePeriodAsync(ct);
        var session = await _dueRepo.GetActiveSessionAsync(ct);
        var schedules = await _settings.GetJobSchedulesAsync(ct);
        var recentExecs = await _outboxRepo.GetJobExecutionsAsync(null, 1, 10, ct);

        return new DashboardSummaryDto(
            totalRaw,
            unsyncedRaw,
            todayRaw,
            todayEmp,
            devices.Count(d => d.Status),
            devices.Count,
            todaySms,
            pendingOutbox,
            failedOutbox,
            dryRun,
            period?.PeriodName,
            session?.SessionName,
            schedules,
            recentExecs.Items);
    }
}
