using System.Net;
using System.Text;
using BSS.Domain.Interfaces;
using BSS.Domain.Models;
using Microsoft.Extensions.Logging;

namespace BSS.Business.Services;

public class NotificationTestService : INotificationTestService
{
    private readonly ISettingsService _settings;
    private readonly ISmsNotificationService _smsService;
    private readonly IEmailService _emailService;
    private readonly ICollectionReportService _collectionReports;
    private readonly IDueListReportService _dueReports;
    private readonly ICollectionRepository _collectionRepo;
    private readonly ICsvExportService _csvExport;
    private readonly ITemplateRenderer _renderer;
    private readonly ILogger<NotificationTestService> _logger;

    public NotificationTestService(
        ISettingsService settings,
        ISmsNotificationService smsService,
        IEmailService emailService,
        ICollectionReportService collectionReports,
        IDueListReportService dueReports,
        ICollectionRepository collectionRepo,
        ICsvExportService csvExport,
        ITemplateRenderer renderer,
        ILogger<NotificationTestService> logger)
    {
        _settings = settings;
        _smsService = smsService;
        _emailService = emailService;
        _collectionReports = collectionReports;
        _dueReports = dueReports;
        _collectionRepo = collectionRepo;
        _csvExport = csvExport;
        _renderer = renderer;
        _logger = logger;
    }

    public async Task<SingleTestNotificationResult> SendSingleTestAsync(SendTestNotificationRequest request, string actor, CancellationToken ct = default)
    {
        if (!request.SendSms && !request.SendEmail)
            return new SingleTestNotificationResult(null, null, null, null, "Select at least one channel (SendSms or SendEmail).");

        var whitelistSms = await _settings.GetSettingValueAsync("Notifications:TestSmsRecipient", string.Empty, ct);
        var whitelistEmail = await _settings.GetSettingValueAsync("Notifications:TestEmailRecipient", string.Empty, ct);
        var nowLocal = await TimeZoneHelper.GetNowInConfiguredZoneAsync(_settings, ct);

        string? actualSmsText = null;
        string? actualEmailSubject = null;
        string? actualEmailHtml = null;
        IReadOnlyList<EmailAttachmentDto>? attachments = null;
        int? attachmentBytes = null;

        if (request.UseActualData)
        {
            var dailyFlex = await _settings.GetSettingValueAsync("Collection:DailyAlertFlexShortValue", "dailycollectionalert", ct);
            var monthlyFlex = await _settings.GetSettingValueAsync("Collection:MonthlyAlertFlexShortValue", "monthlycollectionalert", ct);
            var csvFileName = await _settings.GetSettingValueAsync("DueList:CsvFileName", "DueList.csv", ct);

            var daily = await _collectionReports.PreviewDailyAsync(nowLocal.Date, ct);
            var monthly = await _collectionReports.PreviewMonthlyAsync(nowLocal.Year, nowLocal.Month, ct);
            var dueReport = await _dueReports.GenerateReportAsync(ct);

            var dailyEmailTmpl = (await _collectionRepo.ResolveAlertRecipientsAsync(dailyFlex, emailOnly: true, smsOnly: false, ct: ct)).MessageTemplate;
            var monthlyEmailTmpl = (await _collectionRepo.ResolveAlertRecipientsAsync(monthlyFlex, emailOnly: true, smsOnly: false, ct: ct)).MessageTemplate;
            var dailySmsTmpl = (await _collectionRepo.ResolveAlertRecipientsAsync(dailyFlex, emailOnly: false, smsOnly: true, ct: ct)).MessageTemplate;

            if (request.SendSms && string.IsNullOrWhiteSpace(request.SmsMessage))
            {
                var baseSms = !string.IsNullOrWhiteSpace(dailySmsTmpl)
                    ? _renderer.Render(dailySmsTmpl, daily.PeriodLabel, Math.Round(daily.TotalNetReceived))
                    : $"BSS Daily ({daily.PeriodLabel}): {Math.Round(daily.TotalNetReceived):N0} BDT";
                actualSmsText = $"{baseSms} | Monthly: {Math.Round(monthly.TotalNetReceived):N0} BDT | Due: {dueReport.TotalStudents} stds ({Math.Round(dueReport.GrandTotalDue):N0} BDT)";
            }

            if (request.SendEmail && string.IsNullOrWhiteSpace(request.EmailHtmlBody))
            {
                var csvBytes = _csvExport.BuildDueListCsv(dueReport.Students);
                attachments = [new EmailAttachmentDto(csvFileName, csvBytes, "text/csv")];
                attachmentBytes = csvBytes.Length;

                var sb = new StringBuilder();
                sb.Append("<div style='font-family:Arial,sans-serif;color:#0f172a'>");
                sb.Append($"<h2 style='margin-bottom:4px'>BSS Live Data Snapshot — {nowLocal:dd MMM yyyy hh:mm tt}</h2>");
                sb.Append("<hr/>");
                sb.Append($"<h3>1. Daily Collection ({WebUtility.HtmlEncode(daily.PeriodLabel)})</h3>");
                sb.Append(CollectionReportService.BuildHtmlReport(daily, dailyEmailTmpl ?? "{0} Collection: {1}", _renderer));
                sb.Append($"<h3 style='margin-top:20px'>2. Monthly Collection ({WebUtility.HtmlEncode(monthly.PeriodLabel)})</h3>");
                sb.Append(CollectionReportService.BuildHtmlReport(monthly, monthlyEmailTmpl ?? "{0} Collection: {1}", _renderer));
                sb.Append($"<h3 style='margin-top:20px'>3. Tuition Fee Due Summary ({WebUtility.HtmlEncode(dueReport.SessionName)})</h3>");
                sb.Append(DueListReportService.BuildHtmlSummary(dueReport, nowLocal));
                sb.Append("</div>");

                actualEmailHtml = sb.ToString();
                actualEmailSubject = string.IsNullOrWhiteSpace(request.EmailSubject)
                    ? $"BSS Live Data Report (Collection + Tuition Due List) — {nowLocal:dd MMM yyyy}"
                    : request.EmailSubject.Trim();
            }
        }

        SmsSendResult? smsResult = null;
        EmailSendResult? emailResult = null;
        string? smsTargetUsed = null;
        string? emailTargetUsed = null;
        string? smsTextFinal = null;
        string? emailSubjectFinal = null;

        if (request.SendSms)
        {
            var candidateSms = !string.IsNullOrWhiteSpace(request.SmsRecipient)
                ? request.SmsRecipient.Trim()
                : NotificationSafetyGuard.SplitList(whitelistSms).FirstOrDefault() ?? string.Empty;

            if (string.IsNullOrWhiteSpace(candidateSms) || !NotificationSafetyGuard.IsSmsAllowed(candidateSms, whitelistSms))
            {
                return new SingleTestNotificationResult(
                    null, null, candidateSms, null,
                    "SMS target is not configured in Notifications:TestSmsRecipient or is not whitelisted.");
            }

            smsTargetUsed = candidateSms;
            smsTextFinal = !string.IsNullOrWhiteSpace(request.SmsMessage)
                ? request.SmsMessage.Trim()
                : (actualSmsText ?? $"BSS Automation live SMS test OK ({nowLocal:yyyy-MM-dd HH:mm:ss}).");

            _logger.LogInformation("Actor {Actor} dispatching 1-time safe live test SMS to {Recipient} (UseActualData={Actual}, SimulateOnly={Sim}).",
                actor, candidateSms, request.UseActualData, request.SimulateOnly);
            smsResult = await _smsService.SendSmsAsync(
                new SmsSendRequest(
                    candidateSms,
                    smsTextFinal,
                    "Single Live Test SMS",
                    "TEST-SMS",
                    $"test-sms:{Guid.NewGuid():N}",
                    BypassDryRun: !request.SimulateOnly),
                ct);
        }

        if (request.SendEmail)
        {
            var candidateEmail = !string.IsNullOrWhiteSpace(request.EmailRecipient)
                ? request.EmailRecipient.Trim()
                : NotificationSafetyGuard.SplitList(whitelistEmail).FirstOrDefault() ?? string.Empty;

            if (string.IsNullOrWhiteSpace(candidateEmail) || !NotificationSafetyGuard.IsEmailAllowed(candidateEmail, whitelistEmail))
            {
                return new SingleTestNotificationResult(
                    smsResult, null, smsTargetUsed, candidateEmail,
                    "Email target is not configured in Notifications:TestEmailRecipient or is not whitelisted.",
                    smsTextFinal);
            }

            emailTargetUsed = candidateEmail;
            emailSubjectFinal = actualEmailSubject ?? (string.IsNullOrWhiteSpace(request.EmailSubject)
                ? $"BSS Automation Live SMTP Test ({nowLocal:yyyy-MM-dd HH:mm:ss})"
                : request.EmailSubject.Trim());
            var htmlBody = actualEmailHtml ?? (string.IsNullOrWhiteSpace(request.EmailHtmlBody)
                ? $"<p><strong>BSS Automation Suite</strong> live SMTP verification succeeded at <code>{WebUtility.HtmlEncode(nowLocal.ToString("yyyy-MM-dd HH:mm:ss zzz"))}</code>.</p><p>Sent cleanly in single-shot whitelist test mode (DryRun remained ON for all scheduled jobs).</p>"
                : request.EmailHtmlBody);

            _logger.LogInformation("Actor {Actor} dispatching 1-time safe live test Email to {Recipient} (UseActualData={Actual}, AttachmentBytes={Bytes}, SimulateOnly={Sim}).",
                actor, candidateEmail, request.UseActualData, attachmentBytes ?? 0, request.SimulateOnly);
            emailResult = await _emailService.SendEmailAsync(
                new EmailSendRequest(
                    [candidateEmail],
                    [],
                    emailSubjectFinal,
                    htmlBody,
                    PrimaryEmailSettingId: request.EmailSettingId,
                    Attachments: attachments,
                    BypassDryRun: !request.SimulateOnly),
                ct);
        }

        return new SingleTestNotificationResult(
            smsResult,
            emailResult,
            smsTargetUsed,
            emailTargetUsed,
            null,
            smsTextFinal,
            emailSubjectFinal,
            attachmentBytes);
    }
}
