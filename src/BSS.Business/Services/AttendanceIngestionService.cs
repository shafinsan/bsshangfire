using System.Text.Json;
using BSS.Domain.Entities;
using BSS.Domain.Enums;
using BSS.Domain.Interfaces;
using BSS.Domain.Models;

namespace BSS.Business.Services;

public class AttendanceIngestionService : IAttendanceIngestionService
{
    private readonly IAttendanceRepository _attendanceRepo;
    private readonly IOutboxRepository _outboxRepo;
    private readonly ISettingsService _settings;
    private readonly ITemplateRenderer _renderer;

    public AttendanceIngestionService(
        IAttendanceRepository attendanceRepo,
        IOutboxRepository outboxRepo,
        ISettingsService settings,
        ITemplateRenderer renderer)
    {
        _attendanceRepo = attendanceRepo;
        _outboxRepo = outboxRepo;
        _settings = settings;
        _renderer = renderer;
    }

    public async Task<PunchBatchResponse> IngestBatchAsync(PunchBatchRequest request, CancellationToken ct = default)
    {
        if (request.Punches.Count == 0)
            return new PunchBatchResponse(0, 0, 0, 0);

        var (inserted, duplicates) = await _attendanceRepo.BulkInsertPunchesIdempotentAsync(request.Punches, ct);

        int queuedSms = 0;
        var enableRealtimeSms = await _settings.GetBoolSettingAsync("Sms:EnableRealtimePunchSms", true, ct);
        if (enableRealtimeSms && inserted > 0)
        {
            var nowLocal = await TimeZoneHelper.GetNowInConfiguredZoneAsync(_settings, ct);
            var todayLocal = nowLocal.Date;
            var maxDailyCap = await _settings.GetIntSettingAsync("Sms:PunchDailyCap", 1, ct);
            var maxRetries = await _settings.GetIntSettingAsync("System:OutboxMaxRetries", 5, ct);
            var studentPrefix = await _settings.GetSettingValueAsync("Attendance:StudentPrefix", "1100", ct);
            var empPrefix = await _settings.GetSettingValueAsync("Attendance:EmployeePrefix", "2200", ct);
            var stuTemplate = await _settings.GetSettingValueAsync("Attendance:StudentPunchSmsTemplate", "", ct);
            var empTemplate = await _settings.GetSettingValueAsync("Attendance:EmployeePunchSmsTemplate", "", ct);
            var fallbackTemplate = await _settings.GetSettingValueAsync("Attendance:FallbackPunchSmsTemplate", "", ct);

            // Queue instant SMS only for today's punches (never spam parents when syncing historical offline logs)
            var todayPunches = request.Punches
                .Where(p => p.PunchDate.Date == todayLocal)
                .GroupBy(p => p.EnrollmentNumber)
                .Select(g => g.OrderBy(x => x.PunchTime).First());

            foreach (var punch in todayPunches)
            {
                var enrollStr = punch.EnrollmentNumber.ToString();
                if (await _attendanceRepo.HasDailyPunchSmsBeenSentAsync(enrollStr, todayLocal, maxDailyCap, ct))
                    continue;

                var contact = await _attendanceRepo.FindPersonContactByEnrollmentAsync(enrollStr, studentPrefix, empPrefix, ct);
                if (contact == null || string.IsNullOrWhiteSpace(contact.Mobile))
                    continue;

                var shortId = enrollStr.Length >= 4 ? enrollStr[^4..] : enrollStr;
                var template = contact.PersonType == "Student"
                    ? stuTemplate
                    : (contact.PersonType == "Employee" ? empTemplate : fallbackTemplate);

                var msg = _renderer.RenderNamed(template, new Dictionary<string, string?>
                {
                    ["Name"] = contact.Name,
                    ["ShortId"] = shortId,
                    ["EnrollmentNumber"] = enrollStr,
                    ["Date"] = punch.PunchDate.ToString("dd-MM-yyyy"),
                    ["Time"] = punch.PunchTime.ToString(@"hh\:mm\:ss")
                });

                await _outboxRepo.EnqueueAsync(new NotificationOutbox
                {
                    Channel = NotificationChannel.Sms,
                    Recipient = contact.Mobile,
                    Subject = "Attendance",
                    Body = msg,
                    MetadataJson = JsonSerializer.Serialize(new { EnrollmentNumber = enrollStr, Type = "PunchSms" }),
                    Status = OutboxStatus.Pending,
                    MaxRetries = maxRetries,
                    IdempotencyKey = $"punch-sms:{enrollStr}:{todayLocal:yyyy-MM-dd}",
                    CreatedAt = DateTime.UtcNow
                }, ct);

                queuedSms++;
            }
        }

        return new PunchBatchResponse(request.Punches.Count, inserted, duplicates, queuedSms);
    }

    public Task<PagedResult<RawPunchDto>> GetRawPunchesAsync(DateTime? fromDate, DateTime? toDate, int? enrollmentNumber, bool? syncStatus, int page, int pageSize, CancellationToken ct = default)
        => _attendanceRepo.GetRawPunchesAsync(fromDate, toDate, enrollmentNumber, syncStatus, page, pageSize, ct);

    public Task<PagedResult<EmployeeAttendanceDto>> GetEmployeeAttendanceAsync(DateTime? fromDate, DateTime? toDate, string? empIdSearch, int page, int pageSize, CancellationToken ct = default)
        => _attendanceRepo.GetEmployeeAttendanceAsync(fromDate, toDate, empIdSearch, page, pageSize, ct);
}
