using BSS.Domain.Entities;
using BSS.Domain.Interfaces;
using BSS.Domain.Models;
using BSS.Domain.Options;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace BSS.Business.Services;

public class SettingsService : ISettingsService
{
    private const string SystemSettingsCacheKey = "bss:system-settings";
    private const string ServiceSettingsCacheKey = "bss:service-settings";
    private static readonly SemaphoreSlim _settingsCacheLock = new(1, 1);
    private static readonly SemaphoreSlim _serviceCacheLock = new(1, 1);

    private readonly ISettingsRepository _repo;
    private readonly IMemoryCache _cache;
    private readonly ScaleOptions _scale;

    public SettingsService(ISettingsRepository repo, IMemoryCache cache, IOptions<ScaleOptions> scale)
    {
        _repo = repo;
        _cache = cache;
        _scale = scale.Value;
    }

    public async Task<IReadOnlyList<SystemSettingDto>> GetSystemSettingsAsync(CancellationToken ct = default)
    {
        var map = await GetCachedSettingsMapAsync(ct);
        return map.Values
            .OrderBy(x => x.Category)
            .ThenBy(x => x.Key)
            .Select(x => new SystemSettingDto(
                x.Key,
                x.Category,
                x.IsSensitive ? "********" : x.Value,
                x.DataType,
                x.Description,
                x.IsSensitive,
                x.UpdatedAt,
                x.UpdatedBy))
            .ToList();
    }

    public async Task<string> GetSettingValueAsync(string key, string fallback = "", CancellationToken ct = default)
    {
        var map = await GetCachedSettingsMapAsync(ct);
        return map.TryGetValue(key, out var item) && !string.IsNullOrEmpty(item.Value)
            ? item.Value
            : fallback;
    }

    public async Task<int> GetIntSettingAsync(string key, int fallback, CancellationToken ct = default)
    {
        var raw = await GetSettingValueAsync(key, string.Empty, ct);
        return int.TryParse(raw, out var parsed) ? parsed : fallback;
    }

    public async Task<bool> GetBoolSettingAsync(string key, bool fallback, CancellationToken ct = default)
    {
        var raw = await GetSettingValueAsync(key, string.Empty, ct);
        return bool.TryParse(raw, out var parsed) ? parsed : fallback;
    }

    public async Task UpdateSystemSettingsAsync(UpdateSystemSettingsRequest request, string actor, CancellationToken ct = default)
    {
        await _repo.UpsertSystemSettingsAsync(request.Items, actor, ct);
        _cache.Remove(SystemSettingsCacheKey);
        _cache.Remove(DashboardService.SummaryCacheKey);
    }

    public async Task<IReadOnlyList<ServiceSettingDto>> GetServiceSettingsAsync(CancellationToken ct = default)
    {
        var list = await GetCachedServiceSettingsAsync(ct);
        return list.Select(s => new ServiceSettingDto(
            s.ServiceId,
            s.ServiceName,
            s.ServiceShortName,
            s.Email,
            s.AlternativeEmail,
            s.Status,
            s.UpdatedDate)).ToList();
    }

    public async Task<bool> IsServiceActiveAsync(string serviceShortName, CancellationToken ct = default)
    {
        var service = await GetServiceSettingByShortNameAsync(serviceShortName, ct);
        return service?.Status == true;
    }

    public async Task<BssServiceSetting?> GetServiceSettingByShortNameAsync(string shortName, CancellationToken ct = default)
    {
        var list = await GetCachedServiceSettingsAsync(ct);
        return list.FirstOrDefault(s => string.Equals(s.ServiceShortName.Trim(), shortName.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    public async Task<bool> ToggleServiceStatusAsync(int serviceId, bool enabled, string actor, CancellationToken ct = default)
    {
        var ok = await _repo.ToggleServiceStatusAsync(serviceId, enabled, actor, ct);
        if (ok)
        {
            _cache.Remove(ServiceSettingsCacheKey);
            _cache.Remove(DashboardService.SummaryCacheKey);
        }
        return ok;
    }

    public async Task<IReadOnlyList<EmailSettingDto>> GetEmailSettingsAsync(CancellationToken ct = default)
    {
        var items = await _repo.GetEmailSettingsAsync(ct);
        return items.Select(e => new EmailSettingDto(
            e.EmailId,
            e.EmailName,
            e.EmailShortName,
            !string.IsNullOrWhiteSpace(e.SmtpAuthenticatePassword),
            e.Status,
            e.UpdateDate)).ToList();
    }

    public async Task<EmailSettingDto> UpsertEmailSettingAsync(int? emailId, UpdateEmailSettingRequest request, string actor, CancellationToken ct = default)
    {
        var saved = await _repo.UpsertEmailSettingAsync(emailId, request, actor, ct);
        return new EmailSettingDto(
            saved.EmailId,
            saved.EmailName,
            saved.EmailShortName,
            !string.IsNullOrWhiteSpace(saved.SmtpAuthenticatePassword),
            saved.Status,
            saved.UpdateDate);
    }

    public async Task<IReadOnlyList<JobScheduleDto>> GetJobSchedulesAsync(CancellationToken ct = default)
    {
        var list = await _repo.GetJobSchedulesAsync(ct);
        return list.Select(j => new JobScheduleDto(
            j.JobKey,
            j.DisplayName,
            j.ServiceShortName,
            j.CronExpression,
            j.TriggerDaysCsv,
            j.RunOnMonthEnd,
            j.IsEnabled,
            j.TimeZoneId,
            j.LastRunAt,
            j.LastStatus,
            j.LastSummary)).ToList();
    }

    public async Task<JobScheduleDto?> UpdateJobScheduleAsync(string jobKey, UpdateJobScheduleRequest request, string actor, CancellationToken ct = default)
    {
        var updated = await _repo.UpdateJobScheduleAsync(jobKey, request, actor, ct);
        if (updated == null) return null;
        _cache.Remove(DashboardService.SummaryCacheKey);

        return new JobScheduleDto(
            updated.JobKey,
            updated.DisplayName,
            updated.ServiceShortName,
            updated.CronExpression,
            updated.TriggerDaysCsv,
            updated.RunOnMonthEnd,
            updated.IsEnabled,
            updated.TimeZoneId,
            updated.LastRunAt,
            updated.LastStatus,
            updated.LastSummary);
    }

    public async Task<IReadOnlyList<TemplateDto>> GetTemplatesAsync(string? valueSetShortName = null, CancellationToken ct = default)
    {
        var setName = string.IsNullOrWhiteSpace(valueSetShortName)
            ? await GetSettingValueAsync("DueAlert:FlexValueSetShortName", "sma", ct)
            : valueSetShortName;

        return await _repo.GetTemplatesAsync(setName, ct);
    }

    public Task<bool> UpdateTemplateAsync(int flexValueId, string templateText, string actor, CancellationToken ct = default)
        => _repo.UpdateTemplateAsync(flexValueId, templateText, actor, ct);

    public Task<PagedResult<AuditTrailDto>> GetAuditTrailsAsync(int page, int pageSize, CancellationToken ct = default)
        => _repo.GetAuditTrailsAsync(page, pageSize, ct);

    private async Task<Dictionary<string, AutomationSetting>> GetCachedSettingsMapAsync(CancellationToken ct)
    {
        if (_cache.TryGetValue(SystemSettingsCacheKey, out Dictionary<string, AutomationSetting>? cached) && cached != null)
            return cached;

        await _settingsCacheLock.WaitAsync(ct);
        try
        {
            if (_cache.TryGetValue(SystemSettingsCacheKey, out cached) && cached != null)
                return cached;

            var list = await _repo.GetAllSystemSettingsAsync(ct);
            var map = list.ToDictionary(x => x.Key, StringComparer.OrdinalIgnoreCase);
            _cache.Set(SystemSettingsCacheKey, map, TimeSpan.FromSeconds(Math.Max(5, _scale.SettingsCacheSeconds)));
            return map;
        }
        finally
        {
            _settingsCacheLock.Release();
        }
    }

    private async Task<IReadOnlyList<BssServiceSetting>> GetCachedServiceSettingsAsync(CancellationToken ct)
    {
        if (_cache.TryGetValue(ServiceSettingsCacheKey, out IReadOnlyList<BssServiceSetting>? cached) && cached != null)
            return cached;

        await _serviceCacheLock.WaitAsync(ct);
        try
        {
            if (_cache.TryGetValue(ServiceSettingsCacheKey, out cached) && cached != null)
                return cached;

            var list = await _repo.GetServiceSettingsAsync(ct);
            _cache.Set(ServiceSettingsCacheKey, list, TimeSpan.FromSeconds(Math.Max(5, _scale.SettingsCacheSeconds)));
            return list;
        }
        finally
        {
            _serviceCacheLock.Release();
        }
    }
}
