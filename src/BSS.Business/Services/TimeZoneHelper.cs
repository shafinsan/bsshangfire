using BSS.Domain.Interfaces;

namespace BSS.Business.Services;

public static class TimeZoneHelper
{
    public static async Task<DateTime> GetNowInConfiguredZoneAsync(ISettingsService settings, CancellationToken ct = default)
    {
        var tzId = await settings.GetSettingValueAsync("System:TimeZoneId", TimeZoneInfo.Local.Id, ct);
        var tz = ResolveTimeZone(tzId);
        return TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz);
    }

    public static TimeZoneInfo ResolveTimeZone(string? tzId)
    {
        if (string.IsNullOrWhiteSpace(tzId))
            return TimeZoneInfo.Local;

        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(tzId);
        }
        catch
        {
            return TimeZoneInfo.Local;
        }
    }
}
