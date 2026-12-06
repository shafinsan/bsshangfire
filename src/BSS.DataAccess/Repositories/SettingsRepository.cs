using System.Text.Json;
using BSS.Domain.Entities;
using BSS.Domain.Interfaces;
using BSS.Domain.Models;
using BSS.Domain.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BSS.DataAccess.Repositories;

public class SettingsRepository : ISettingsRepository
{
    private readonly BssDbContext _db;
    private readonly ScaleOptions _scale;

    public SettingsRepository(BssDbContext db, IOptions<ScaleOptions> scale)
    {
        _db = db;
        _scale = scale.Value;
    }

    public async Task<IReadOnlyList<AutomationSetting>> GetAllSystemSettingsAsync(CancellationToken ct = default)
        => await _db.AutomationSettings.AsNoTracking().OrderBy(x => x.Category).ThenBy(x => x.Key).ToListAsync(ct);

    public async Task<AutomationSetting?> GetSystemSettingAsync(string key, CancellationToken ct = default)
        => await _db.AutomationSettings.AsNoTracking().FirstOrDefaultAsync(x => x.Key == key, ct);

    public async Task UpsertSystemSettingsAsync(IEnumerable<SystemSettingUpdateItem> items, string actor, CancellationToken ct = default)
    {
        var list = items.ToList();
        if (list.Count == 0) return;

        var keys = list.Select(x => x.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var existing = await _db.AutomationSettings.Where(x => keys.Contains(x.Key)).ToDictionaryAsync(x => x.Key, StringComparer.OrdinalIgnoreCase, ct);
        var now = DateTime.UtcNow;

        foreach (var item in list)
        {
            if (existing.TryGetValue(item.Key, out var row))
            {
                var oldVal = row.IsSensitive ? "***" : row.Value;
                var newVal = row.IsSensitive ? "***" : item.Value;
                if (!string.Equals(row.Value, item.Value, StringComparison.Ordinal))
                {
                    row.Value = item.Value;
                    row.UpdatedAt = now;
                    row.UpdatedBy = actor;
                    _db.AuditTrails.Add(new AuditTrail
                    {
                        Actor = actor,
                        Action = "UpdateSetting",
                        EntityName = "auto.SystemSettings",
                        EntityKey = item.Key,
                        OldValueJson = JsonSerializer.Serialize(new { Value = oldVal }),
                        NewValueJson = JsonSerializer.Serialize(new { Value = newVal }),
                        CreatedAt = now
                    });
                }
            }
            else
            {
                _db.AutomationSettings.Add(new AutomationSetting
                {
                    Key = item.Key,
                    Category = item.Key.Contains(':') ? item.Key.Split(':')[0] : "Custom",
                    Value = item.Value,
                    DataType = "string",
                    Description = "User-defined setting",
                    IsSensitive = false,
                    UpdatedAt = now,
                    UpdatedBy = actor
                });
                _db.AuditTrails.Add(new AuditTrail
                {
                    Actor = actor,
                    Action = "CreateSetting",
                    EntityName = "auto.SystemSettings",
                    EntityKey = item.Key,
                    NewValueJson = JsonSerializer.Serialize(new { item.Value }),
                    CreatedAt = now
                });
            }
        }

        await _db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<BssServiceSetting>> GetServiceSettingsAsync(CancellationToken ct = default)
        => await _db.ServiceSettings.AsNoTracking().OrderBy(x => x.ServiceId).ToListAsync(ct);

    public async Task<BssServiceSetting?> GetServiceByShortNameAsync(string shortName, CancellationToken ct = default)
    {
        var normalized = shortName.Trim().ToLower();
        return await _db.ServiceSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.ServiceShortName.ToLower() == normalized, ct);
    }

    public async Task<bool> ToggleServiceStatusAsync(int serviceId, bool enabled, string actor, CancellationToken ct = default)
    {
        var entity = await _db.ServiceSettings.FirstOrDefaultAsync(x => x.ServiceId == serviceId, ct);
        if (entity == null) return false;

        var oldStatus = entity.Status;
        entity.Status = enabled;
        entity.UpdatedDate = DateTime.UtcNow.Date;

        _db.AuditTrails.Add(new AuditTrail
        {
            Actor = actor,
            Action = "ToggleService",
            EntityName = "BSS_SERVICE_SETTINGS",
            EntityKey = entity.ServiceShortName,
            OldValueJson = JsonSerializer.Serialize(new { Status = oldStatus }),
            NewValueJson = JsonSerializer.Serialize(new { Status = enabled }),
            CreatedAt = DateTime.UtcNow
        });

        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<IReadOnlyList<BssEmailSetting>> GetEmailSettingsAsync(CancellationToken ct = default)
        => await _db.EmailSettings.AsNoTracking().OrderBy(x => x.EmailId).ToListAsync(ct);

    public async Task<BssEmailSetting?> GetEmailSettingByIdAsync(int emailId, CancellationToken ct = default)
        => await _db.EmailSettings.AsNoTracking().FirstOrDefaultAsync(x => x.EmailId == emailId, ct);

    public async Task<BssEmailSetting> UpsertEmailSettingAsync(int? emailId, UpdateEmailSettingRequest request, string actor, CancellationToken ct = default)
    {
        BssEmailSetting? entity = emailId.HasValue
            ? await _db.EmailSettings.FirstOrDefaultAsync(x => x.EmailId == emailId.Value, ct)
            : null;

        var now = DateTime.UtcNow;
        if (entity == null)
        {
            entity = new BssEmailSetting
            {
                EmailName = request.EmailName.Trim(),
                EmailShortName = request.EmailShortName.Trim(),
                Password = request.NewSmtpPassword ?? string.Empty,
                SmtpAuthenticatePassword = request.NewSmtpPassword ?? string.Empty,
                Status = request.Status,
                UpdateDate = now
            };
            _db.EmailSettings.Add(entity);
        }
        else
        {
            entity.EmailName = request.EmailName.Trim();
            entity.EmailShortName = request.EmailShortName.Trim();
            if (!string.IsNullOrWhiteSpace(request.NewSmtpPassword))
            {
                entity.SmtpAuthenticatePassword = request.NewSmtpPassword;
                entity.Password = request.NewSmtpPassword;
            }
            entity.Status = request.Status;
            entity.UpdateDate = now;
        }

        _db.AuditTrails.Add(new AuditTrail
        {
            Actor = actor,
            Action = emailId.HasValue ? "UpdateEmailSetting" : "CreateEmailSetting",
            EntityName = "BSS_EMAIL_SETTINGS",
            EntityKey = request.EmailName,
            NewValueJson = JsonSerializer.Serialize(new { request.EmailName, request.EmailShortName, request.Status, PasswordChanged = !string.IsNullOrWhiteSpace(request.NewSmtpPassword) }),
            CreatedAt = now
        });

        await _db.SaveChangesAsync(ct);
        return entity;
    }

    public async Task<IReadOnlyList<JobScheduleConfig>> GetJobSchedulesAsync(CancellationToken ct = default)
        => await _db.JobScheduleConfigs.AsNoTracking().OrderBy(x => x.JobKey).ToListAsync(ct);

    public async Task<JobScheduleConfig?> GetJobScheduleAsync(string jobKey, CancellationToken ct = default)
        => await _db.JobScheduleConfigs.AsNoTracking().FirstOrDefaultAsync(x => x.JobKey == jobKey, ct);

    public async Task<JobScheduleConfig?> UpdateJobScheduleAsync(string jobKey, UpdateJobScheduleRequest request, string actor, CancellationToken ct = default)
    {
        var entity = await _db.JobScheduleConfigs.FirstOrDefaultAsync(x => x.JobKey == jobKey, ct);
        if (entity == null) return null;

        var oldJson = JsonSerializer.Serialize(new { entity.CronExpression, entity.TriggerDaysCsv, entity.RunOnMonthEnd, entity.IsEnabled, entity.TimeZoneId });
        entity.CronExpression = request.CronExpression.Trim();
        entity.TriggerDaysCsv = string.IsNullOrWhiteSpace(request.TriggerDaysCsv) ? null : request.TriggerDaysCsv.Trim();
        entity.RunOnMonthEnd = request.RunOnMonthEnd;
        entity.IsEnabled = request.IsEnabled;
        entity.TimeZoneId = string.IsNullOrWhiteSpace(request.TimeZoneId) ? entity.TimeZoneId : request.TimeZoneId.Trim();
        entity.UpdatedAt = DateTime.UtcNow;

        _db.AuditTrails.Add(new AuditTrail
        {
            Actor = actor,
            Action = "UpdateJobSchedule",
            EntityName = "auto.JobScheduleConfigs",
            EntityKey = jobKey,
            OldValueJson = oldJson,
            NewValueJson = JsonSerializer.Serialize(request),
            CreatedAt = DateTime.UtcNow
        });

        await _db.SaveChangesAsync(ct);
        return entity;
    }

    public async Task UpdateJobLastRunAsync(string jobKey, string status, string? summary, CancellationToken ct = default)
    {
        var entity = await _db.JobScheduleConfigs.FirstOrDefaultAsync(x => x.JobKey == jobKey, ct);
        if (entity == null) return;
        entity.LastRunAt = DateTime.UtcNow;
        entity.LastStatus = status;
        entity.LastSummary = summary;
        await _db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<TemplateDto>> GetTemplatesAsync(string valueSetShortName, CancellationToken ct = default)
    {
        var normalized = valueSetShortName.Trim().ToLower();
        return await (
            from fv in _db.FlexValues.AsNoTracking()
            join fvs in _db.FlexValueSets.AsNoTracking() on fv.FlexValueSetId equals fvs.FlexValueSetId
            where fvs.FlexValueShortName != null && fvs.FlexValueShortName.ToLower() == normalized
            orderby fv.FlexValueId
            select new TemplateDto(fv.FlexValueId, fv.FlexValue, fv.FlexShortValue, fv.Attribute1, fv.Attribute2)
        ).ToListAsync(ct);
    }

    public async Task<bool> UpdateTemplateAsync(int flexValueId, string templateText, string actor, CancellationToken ct = default)
    {
        var entity = await _db.FlexValues.FirstOrDefaultAsync(x => x.FlexValueId == flexValueId, ct);
        if (entity == null) return false;

        var oldVal = entity.Attribute2;
        entity.Attribute2 = templateText;

        _db.AuditTrails.Add(new AuditTrail
        {
            Actor = actor,
            Action = "UpdateTemplate",
            EntityName = "FND_FLEX_VALUE",
            EntityKey = entity.FlexShortValue ?? flexValueId.ToString(),
            OldValueJson = JsonSerializer.Serialize(new { Template = oldVal }),
            NewValueJson = JsonSerializer.Serialize(new { Template = templateText }),
            CreatedAt = DateTime.UtcNow
        });

        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<PagedResult<AuditTrailDto>> GetAuditTrailsAsync(int page, int pageSize, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, _scale.MaxPageSize);

        var query = _db.AuditTrails.AsNoTracking().OrderByDescending(x => x.CreatedAt);
        var total = await query.LongCountAsync(ct);
        var items = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new AuditTrailDto(x.AuditId, x.Actor, x.Action, x.EntityName, x.EntityKey, x.OldValueJson, x.NewValueJson, x.CreatedAt))
            .ToListAsync(ct);

        return new PagedResult<AuditTrailDto>(items, page, pageSize, total, (int)Math.Ceiling(total / (double)pageSize));
    }
}
