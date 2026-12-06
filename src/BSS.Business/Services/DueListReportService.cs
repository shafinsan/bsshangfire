using System.Text;
using BSS.Domain.Entities;
using BSS.Domain.Enums;
using BSS.Domain.Interfaces;
using BSS.Domain.Models;

namespace BSS.Business.Services;

public class DueListReportService : IDueListReportService
{
    private const string JobKey = "tuition-due-list";
    private const string ServiceShortName = "tutuionfee";

    private readonly IDueRepository _dueRepo;
    private readonly ICollectionRepository _collectionRepo;
    private readonly ISettingsService _settings;
    private readonly ISettingsRepository _settingsRepo;
    private readonly IOutboxRepository _outboxRepo;
    private readonly ICsvExportService _csvService;
    private readonly IEmailService _emailService;

    public DueListReportService(
        IDueRepository dueRepo,
        ICollectionRepository collectionRepo,
        ISettingsService settings,
        ISettingsRepository settingsRepo,
        IOutboxRepository outboxRepo,
        ICsvExportService csvService,
        IEmailService emailService)
    {
        _dueRepo = dueRepo;
        _collectionRepo = collectionRepo;
        _settings = settings;
        _settingsRepo = settingsRepo;
        _outboxRepo = outboxRepo;
        _csvService = csvService;
        _emailService = emailService;
    }

    public async Task<DueListReportDto> GenerateReportAsync(CancellationToken ct = default)
    {
        var session = await _dueRepo.GetActiveSessionAsync(ct);
        if (session == null)
            return new DueListReportDto(0, "No Active Session", DateTime.UtcNow, 0, 0m, [], []);

        var rawRows = await _dueRepo.ExecuteFullDueListSpAsync(session.SessionId, ct);
        var studentIds = rawRows.Select(r => r.StudentId).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct().ToList();
        var campusMap = await _dueRepo.GetCampusNamesByStudentIdsAsync(studentIds, ct);

        // Preserve real StudentName (fixes legacy STUDENT_NAME = STUDENT_ID bug!) and enrich CampusName in 1 batch
        var enriched = rawRows.Select(r => r with
        {
            CampusName = campusMap.TryGetValue(r.StudentId, out var cName) ? cName : string.Empty
        }).ToList();

        var classSummaries = enriched
            .GroupBy(r => r.ClassName)
            .Select(g => new ClassWiseDueSummaryDto(
                g.Key,
                g.Count(),
                g.Sum(x => x.DueMonths),
                g.Sum(x => x.TotalDue)))
            .OrderBy(c => c.ClassName)
            .ToList();

        return new DueListReportDto(
            session.SessionId,
            session.SessionName,
            DateTime.UtcNow,
            enriched.Count,
            enriched.Sum(x => x.TotalDue),
            classSummaries,
            enriched);
    }

    public async Task<byte[]> ExportCsvAsync(CancellationToken ct = default)
    {
        var report = await GenerateReportAsync(ct);
        return _csvService.BuildDueListCsv(report.Students);
    }

    public async Task<DueListDispatchResult> RunAndEmailReportAsync(bool force = false, string triggerSource = "Scheduler", CancellationToken ct = default)
    {
        var nowLocal = await TimeZoneHelper.GetNowInConfiguredZoneAsync(_settings, ct);
        var today = nowLocal.Date;
        var lastDayOfMonth = new DateTime(today.Year, today.Month, 1).AddMonths(1).AddDays(-1);
        var idempKey = $"{JobKey}:{today:yyyy-MM-dd}";

        if (string.Equals(triggerSource, "Scheduler", StringComparison.OrdinalIgnoreCase) && !force)
        {
            var schedule = await _settingsRepo.GetJobScheduleAsync(JobKey, ct);
            var triggerDaysRaw = schedule != null && !string.IsNullOrWhiteSpace(schedule.TriggerDaysCsv)
                ? schedule.TriggerDaysCsv
                : await _settings.GetSettingValueAsync("DueList:TriggerDays", "16", ct);
            var runMonthEnd = schedule?.RunOnMonthEnd
                ?? await _settings.GetBoolSettingAsync("DueList:RunOnMonthEnd", true, ct);
            var allowedDays = triggerDaysRaw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(s => int.TryParse(s, out var d) ? d : -1).ToHashSet();

            if (!allowedDays.Contains(today.Day) && !(runMonthEnd && today == lastDayOfMonth))
            {
                return new DueListDispatchResult(false, "SkippedDay", $"Day {today.Day} does not match DueList trigger days.", 0, 0m, false);
            }
        }

        if (!force && await _outboxRepo.HasSucceededJobExecutionAsync(idempKey, ct))
        {
            return new DueListDispatchResult(false, "SkippedIdempotent", $"Tuition due list already sent on {today:yyyy-MM-dd}.", 0, 0m, false);
        }

        var execId = await _outboxRepo.StartJobExecutionAsync(new JobExecutionLog
        {
            JobKey = JobKey,
            IdempotencyKey = idempKey,
            TriggerSource = triggerSource,
            Status = JobExecutionStatus.Running,
            StartedAt = DateTime.UtcNow
        }, ct);

        try
        {
            var service = await _settings.GetServiceSettingByShortNameAsync(ServiceShortName, ct);
            if (service == null || !service.Status)
            {
                const string msg = "Service 'tutuionfee' is inactive or missing in BSS_SERVICE_SETTINGS.";
                await _outboxRepo.CompleteJobExecutionAsync(execId, JobExecutionStatus.SkippedDisabled, 0, 0, 0, 0, msg, null, ct);
                await _settingsRepo.UpdateJobLastRunAsync(JobKey, "SkippedDisabled", msg, ct);
                return new DueListDispatchResult(false, "SkippedDisabled", msg, 0, 0m, false);
            }

            var report = await GenerateReportAsync(ct);
            var csvBytes = _csvService.BuildDueListCsv(report.Students);
            var csvFileName = await _settings.GetSettingValueAsync("DueList:CsvFileName", "DueList.csv", ct);
            var subjectPrefix = await _settings.GetSettingValueAsync("DueList:EmailSubjectPrefix", "Tuition Fee Due List as of", ct);
            var flexKey = await _settings.GetSettingValueAsync("DueList:AlertFlexShortValue", "tutionfeedeulist", ct);

            var recipients = await _collectionRepo.ResolveAlertRecipientsAsync(flexKey, emailOnly: true, smsOnly: false, ct: ct);
            var htmlBody = BuildHtmlSummary(report, nowLocal);

            bool emailed = false;
            if (recipients.Emails.Count > 0)
            {
                var emailRes = await _emailService.SendEmailAsync(new EmailSendRequest(
                    [],
                    recipients.Emails,
                    $"{subjectPrefix} {nowLocal:dd MMMM yyyy hh:mm tt}",
                    htmlBody,
                    service.Email,
                    service.AlternativeEmail,
                    [new EmailAttachmentDto(csvFileName, csvBytes, "text/csv")]), ct);
                emailed = emailRes.Success;
            }

            var summary = $"DueList: {report.TotalStudents} students, TotalDue={report.GrandTotalDue:N2}, Emailed={emailed} ({recipients.Emails.Count} recipients)";
            await _outboxRepo.CompleteJobExecutionAsync(execId, JobExecutionStatus.Succeeded, report.TotalStudents, 1, 0, 0, summary, null, ct);
            await _settingsRepo.UpdateJobLastRunAsync(JobKey, "Succeeded", summary, ct);

            return new DueListDispatchResult(true, "Succeeded", summary, report.TotalStudents, report.GrandTotalDue, emailed);
        }
        catch (Exception ex)
        {
            await _outboxRepo.CompleteJobExecutionAsync(execId, JobExecutionStatus.Failed, 0, 0, 1, 0, null, ex.Message, ct);
            await _settingsRepo.UpdateJobLastRunAsync(JobKey, "Failed", ex.Message, ct);
            throw;
        }
    }

    public static string BuildHtmlSummary(DueListReportDto report, DateTime nowLocal)
    {
        var sb = new StringBuilder();
        sb.Append($"<p style='font-size:15px'>Tuition fee due list summary as of <span style='color:#dc2626;font-weight:bold'>{nowLocal:dd MMMM yyyy hh:mm tt}</span>. Please find the attached CSV for student details.</p>");
        sb.Append("<table cellpadding='6' cellspacing='0' style='border-collapse:collapse;border:1px solid #cbd5e1;font-family:Arial,sans-serif;font-size:13px'>");
        sb.Append("<tr style='background:#15803d;color:#fff'><th>#</th><th>Class Name</th><th>Students</th><th>Due Months</th><th>Total Due Amount</th></tr>");
        for (int i = 0; i < report.ClassSummaries.Count; i++)
        {
            var c = report.ClassSummaries[i];
            sb.Append($"<tr><td>{i + 1}</td><td>{System.Net.WebUtility.HtmlEncode(c.ClassName)}</td><td align='right'>{c.StudentCount}</td><td align='right'>{c.TotalDueMonths}</td><td align='right'>{c.TotalDueAmount:N2}</td></tr>");
        }
        sb.Append($"<tr style='background:#fef3c7;font-weight:bold'><td></td><td>Total</td><td align='right'>{report.TotalStudents}</td><td align='right'>{report.ClassSummaries.Sum(x => x.TotalDueMonths)}</td><td align='right'>{report.GrandTotalDue:N2}</td></tr>");
        sb.Append("</table>");
        return sb.ToString();
    }
}
