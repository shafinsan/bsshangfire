using System.Text;
using System.Text.Json;
using BSS.Domain.Entities;
using BSS.Domain.Enums;
using BSS.Domain.Interfaces;
using BSS.Domain.Models;

namespace BSS.Business.Services;

public class CollectionReportService : ICollectionReportService
{
    private const string DailyJobKey = "daily-collection";
    private const string MonthlyJobKey = "monthly-collection";
    private const string ServiceShortName = "dailymonthlycollection";

    private readonly ICollectionRepository _collectionRepo;
    private readonly ISettingsService _settings;
    private readonly ISettingsRepository _settingsRepo;
    private readonly IOutboxRepository _outboxRepo;
    private readonly IEmailService _emailService;
    private readonly ISmsNotificationService _smsService;
    private readonly ITemplateRenderer _renderer;

    public CollectionReportService(
        ICollectionRepository collectionRepo,
        ISettingsService settings,
        ISettingsRepository settingsRepo,
        IOutboxRepository outboxRepo,
        IEmailService emailService,
        ISmsNotificationService smsService,
        ITemplateRenderer renderer)
    {
        _collectionRepo = collectionRepo;
        _settings = settings;
        _settingsRepo = settingsRepo;
        _outboxRepo = outboxRepo;
        _emailService = emailService;
        _smsService = smsService;
        _renderer = renderer;
    }

    public async Task<CollectionSummaryDto> PreviewDailyAsync(DateTime date, CancellationToken ct = default)
    {
        var rows = await _collectionRepo.ExecuteDailyCollectionSpAsync(date.Date, date.Date, ct);
        return Aggregate("Daily", date.ToString("dd-MMM-yyyy"), rows);
    }

    public async Task<CollectionSummaryDto> PreviewMonthlyAsync(int year, int month, CancellationToken ct = default)
    {
        var first = new DateTime(year, month, 1);
        var last = first.AddMonths(1).AddDays(-1);
        var rows = await _collectionRepo.ExecuteMonthlyCollectionSpAsync(first, last, ct);
        return Aggregate("Monthly", last.ToString("MMMM-yyyy"), rows);
    }

    public Task<CollectionDispatchResult> RunDailyAndNotifyAsync(DateTime date, bool force = false, string triggerSource = "Scheduler", CancellationToken ct = default)
        => ExecuteReportDispatchAsync(
            DailyJobKey,
            $"daily-collection:{date:yyyy-MM-dd}",
            "Daily",
            date.ToString("dd-MMM-yyyy"),
            "Collection:DailyAlertFlexShortValue",
            "dailycollectionalert",
            "Collection:DailyEmailSubject",
            "Daily Collection Report",
            () => _collectionRepo.ExecuteDailyCollectionSpAsync(date.Date, date.Date, ct),
            force,
            triggerSource,
            ct);

    public async Task<CollectionDispatchResult> RunMonthlyAndNotifyAsync(int year, int month, bool force = false, string triggerSource = "Scheduler", CancellationToken ct = default)
    {
        var nowLocal = await TimeZoneHelper.GetNowInConfiguredZoneAsync(_settings, ct);
        var first = new DateTime(year, month, 1);
        var last = first.AddMonths(1).AddDays(-1);

        // When triggered automatically by scheduler, respect JobScheduleConfig TriggerDaysCsv and/or Month-End
        if (string.Equals(triggerSource, "Scheduler", StringComparison.OrdinalIgnoreCase) && !force)
        {
            var schedule = await _settingsRepo.GetJobScheduleAsync(MonthlyJobKey, ct);
            var triggerDays = (schedule?.TriggerDaysCsv ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(s => int.TryParse(s, out var d) ? d : -1)
                .ToHashSet();
            bool monthEndMatch = (schedule?.RunOnMonthEnd ?? true) && nowLocal.Date == last.Date;
            bool triggerDayMatch = triggerDays.Contains(nowLocal.Day);

            if (!monthEndMatch && !triggerDayMatch)
            {
                return new CollectionDispatchResult(false, "Skipped", $"Today ({nowLocal:yyyy-MM-dd}) does not match monthly trigger day or month-end ({last:yyyy-MM-dd}).", null, false, false);
            }
        }

        return await ExecuteReportDispatchAsync(
            MonthlyJobKey,
            $"monthly-collection:{year:D4}-{month:D2}",
            "Monthly",
            last.ToString("MMMM-yyyy"),
            "Collection:MonthlyAlertFlexShortValue",
            "monthlycollectionalert",
            "Collection:MonthlyEmailSubject",
            "Monthly Collection Report",
            () => _collectionRepo.ExecuteMonthlyCollectionSpAsync(first, last, ct),
            force,
            triggerSource,
            ct);
    }

    private async Task<CollectionDispatchResult> ExecuteReportDispatchAsync(
        string jobKey,
        string idempotencyKey,
        string reportType,
        string periodLabel,
        string flexSettingKey,
        string flexFallback,
        string subjectSettingKey,
        string subjectFallback,
        Func<Task<IReadOnlyList<RawCollectionRow>>> loader,
        bool force,
        string triggerSource,
        CancellationToken ct)
    {
        if (!force && await _outboxRepo.HasSucceededJobExecutionAsync(idempotencyKey, ct))
        {
            return new CollectionDispatchResult(false, "SkippedIdempotent", $"{reportType} collection alert already dispatched for {periodLabel}.", null, false, false);
        }

        var execId = await _outboxRepo.StartJobExecutionAsync(new JobExecutionLog
        {
            JobKey = jobKey,
            IdempotencyKey = idempotencyKey,
            TriggerSource = triggerSource,
            Status = JobExecutionStatus.Running,
            StartedAt = DateTime.UtcNow
        }, ct);

        try
        {
            var service = await _settings.GetServiceSettingByShortNameAsync(ServiceShortName, ct);
            if (service == null || !service.Status)
            {
                var msg = "Service 'dailymonthlycollection' is inactive or missing in BSS_SERVICE_SETTINGS.";
                await _outboxRepo.CompleteJobExecutionAsync(execId, JobExecutionStatus.SkippedDisabled, 0, 0, 0, 0, msg, null, ct);
                await _settingsRepo.UpdateJobLastRunAsync(jobKey, "SkippedDisabled", msg, ct);
                return new CollectionDispatchResult(false, "SkippedDisabled", msg, null, false, false);
            }

            var rawRows = await loader();
            var summary = Aggregate(reportType, periodLabel, rawRows);

            if (summary.Breakdown.Count == 0)
            {
                var emptyMsg = $"No bill collection rows found for {periodLabel}.";
                await _outboxRepo.CompleteJobExecutionAsync(execId, JobExecutionStatus.Succeeded, 0, 0, 0, 0, emptyMsg, null, ct);
                await _settingsRepo.UpdateJobLastRunAsync(jobKey, "Succeeded", emptyMsg, ct);
                return new CollectionDispatchResult(true, "NoData", emptyMsg, summary, false, false);
            }

            var flexShort = await _settings.GetSettingValueAsync(flexSettingKey, flexFallback, ct);
            var emailSubject = await _settings.GetSettingValueAsync(subjectSettingKey, subjectFallback, ct);

            var emailRecipients = await _collectionRepo.ResolveAlertRecipientsAsync(flexShort, emailOnly: true, smsOnly: false, ct: ct);
            var smsRecipients = await _collectionRepo.ResolveAlertRecipientsAsync(flexShort, emailOnly: false, smsOnly: true, ct: ct);

            bool emailDispatched = false;
            bool smsDispatched = false;

            if (emailRecipients.Emails.Count > 0)
            {
                var html = BuildHtmlReport(summary, emailRecipients.MessageTemplate ?? "{0} Collection: {1}", _renderer);
                var emailRes = await _emailService.SendEmailAsync(new EmailSendRequest(
                    [],
                    emailRecipients.Emails,
                    $"{emailSubject} - {periodLabel}",
                    html,
                    service.Email,
                    service.AlternativeEmail), ct);
                emailDispatched = emailRes.Success;
            }

            if (smsRecipients.Mobiles.Count > 0)
            {
                var smsBody = _renderer.Render(
                    smsRecipients.MessageTemplate ?? "{0} Total Collection: {1}",
                    periodLabel,
                    Math.Round(summary.TotalNetReceived));

                var smsRes = await _smsService.SendSmsAsync(new SmsSendRequest(
                    string.Join(",", smsRecipients.Mobiles),
                    smsBody,
                    emailSubject,
                    idempotencyKey,
                    idempotencyKey), ct);
                smsDispatched = smsRes.Success;
            }

            var msgSummary = $"{reportType} ({periodLabel}): Net {summary.TotalNetReceived:N2}, Bills={summary.TotalBillCount}, Email={emailDispatched}, SMS={smsDispatched}";
            await _outboxRepo.CompleteJobExecutionAsync(execId, JobExecutionStatus.Succeeded, summary.TotalBillCount, 1, 0, 0, JsonSerializer.Serialize(summary), null, ct);
            await _settingsRepo.UpdateJobLastRunAsync(jobKey, "Succeeded", msgSummary, ct);

            return new CollectionDispatchResult(true, "Succeeded", msgSummary, summary, emailDispatched, smsDispatched);
        }
        catch (Exception ex)
        {
            await _outboxRepo.CompleteJobExecutionAsync(execId, JobExecutionStatus.Failed, 0, 0, 1, 0, null, ex.Message, ct);
            await _settingsRepo.UpdateJobLastRunAsync(jobKey, "Failed", ex.Message, ct);
            throw;
        }
    }

    public static CollectionSummaryDto Aggregate(string reportType, string periodLabel, IReadOnlyList<RawCollectionRow> rows)
    {
        // Filters out zero-amount rows uniformly for BOTH Daily and Monthly (fixes legacy MonthlyCollection bug!)
        var breakdown = rows
            .GroupBy(r => r.ReceiveTypeId)
            .Select(g => new CollectionLineDto(
                g.Key,
                g.Select(x => x.ReceiveTypeName).FirstOrDefault() ?? g.Key,
                g.Sum(x => x.BillAmount),
                g.Sum(x => x.DiscountAmount),
                g.Sum(x => x.BillAmount - x.DiscountAmount),
                g.Count()))
            .Where(x => x.BillAmount != 0m || x.DiscountAmount != 0m)
            .OrderBy(x => x.ReceiveTypeName)
            .ToList();

        return new CollectionSummaryDto(
            reportType,
            periodLabel,
            breakdown.Sum(x => x.BillAmount),
            breakdown.Sum(x => x.DiscountAmount),
            breakdown.Sum(x => x.NetReceived),
            rows.Count,
            rows.Select(x => x.StuHeaderId).Distinct().Count(),
            breakdown);
    }

    public static string BuildHtmlReport(CollectionSummaryDto summary, string headerTemplate, ITemplateRenderer renderer)
    {
        var netSpan = $"<span style='color:#dc2626;font-weight:bold'>{Math.Round(summary.TotalNetReceived, 2):N2}</span>";
        var headerText = renderer.Render(headerTemplate, summary.PeriodLabel, netSpan);
        var sb = new StringBuilder();
        sb.Append($"<p>{headerText}</p>");
        sb.Append("<table cellpadding='6' cellspacing='0' style='border-collapse:collapse;border:1px solid #cbd5e1;font-family:Arial,sans-serif;font-size:13px'>");
        sb.Append("<tr style='background:#0f172a;color:#fff'><th>#</th><th>Receive Type</th><th>Bill Amount</th><th>Discount</th><th>Net Received</th></tr>");
        for (int i = 0; i < summary.Breakdown.Count; i++)
        {
            var item = summary.Breakdown[i];
            sb.Append($"<tr><td>{i + 1}</td><td>{System.Net.WebUtility.HtmlEncode(item.ReceiveTypeName)}</td><td align='right'>{item.BillAmount:N2}</td><td align='right'>{item.DiscountAmount:N2}</td><td align='right'>{item.NetReceived:N2}</td></tr>");
        }
        sb.Append($"<tr style='background:#fef3c7;font-weight:bold'><td></td><td>Total</td><td align='right'>{summary.TotalBillAmount:N2}</td><td align='right'>{summary.TotalDiscountAmount:N2}</td><td align='right'>{summary.TotalNetReceived:N2}</td></tr>");
        sb.Append("</table>");
        sb.Append($"<p><b>Total Bills:</b> {summary.TotalBillCount} &nbsp;|&nbsp; <b>Unique Students:</b> {summary.UniqueStudentCount}</p>");
        return sb.ToString();
    }
}
