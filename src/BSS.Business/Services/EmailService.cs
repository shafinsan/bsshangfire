using BSS.Domain.Interfaces;
using BSS.Domain.Models;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using MimeKit;

namespace BSS.Business.Services;

public class EmailService : IEmailService
{
    private readonly ISettingsRepository _settingsRepo;
    private readonly ISettingsService _settings;
    private readonly ILogger<EmailService> _logger;

    public EmailService(ISettingsRepository settingsRepo, ISettingsService settings, ILogger<EmailService> logger)
    {
        _settingsRepo = settingsRepo;
        _settings = settings;
        _logger = logger;
    }

    public async Task<EmailSendResult> SendEmailAsync(EmailSendRequest request, CancellationToken ct = default)
    {
        var dryRun = await _settings.GetBoolSettingAsync("Notifications:DryRunMode", true, ct);
        if (dryRun && !request.BypassDryRun)
        {
            _logger.LogInformation("[DRY-RUN EMAIL] Subject={Subject}, To={To}, CC={Cc}, Attachments={Att}",
                request.Subject,
                string.Join(",", request.To),
                string.Join(",", request.Cc),
                request.Attachments?.Count ?? 0);
            return new EmailSendResult(true, false, true, null);
        }

        var whitelistOnly = await _settings.GetBoolSettingAsync("Notifications:WhitelistOnlyMode", true, ct);
        var filteredRequest = request;
        if (whitelistOnly || request.BypassDryRun)
        {
            var whitelistCsv = await _settings.GetSettingValueAsync("Notifications:TestEmailRecipient", string.Empty, ct);
            var allowedTo = NotificationSafetyGuard.FilterAllowedEmails(request.To, whitelistCsv);
            var allowedCc = NotificationSafetyGuard.FilterAllowedEmails(request.Cc, whitelistCsv);

            if (allowedTo.Count == 0)
            {
                _logger.LogWarning("Blocked outbound Email to non-whitelisted recipient(s): {To}", string.Join(",", request.To));
                return new EmailSendResult(false, false, false, "Blocked by Notifications:WhitelistOnlyMode policy: recipient not whitelisted.");
            }

            filteredRequest = request with { To = allowedTo, Cc = allowedCc };
        }

        var emailSettings = (await _settingsRepo.GetEmailSettingsAsync(ct))
            .Where(e => e.Status)
            .ToList();

        var orderedCandidates = new List<Domain.Entities.BssEmailSetting>();
        if (filteredRequest.PrimaryEmailSettingId.HasValue)
        {
            var primary = emailSettings.FirstOrDefault(e => e.EmailId == filteredRequest.PrimaryEmailSettingId.Value);
            if (primary != null) orderedCandidates.Add(primary);
        }
        if (filteredRequest.BackupEmailSettingId.HasValue)
        {
            var backup = emailSettings.FirstOrDefault(e => e.EmailId == filteredRequest.BackupEmailSettingId.Value);
            if (backup != null && orderedCandidates.All(c => c.EmailId != backup.EmailId))
                orderedCandidates.Add(backup);
        }
        if (!filteredRequest.PrimaryEmailSettingId.HasValue)
        {
            foreach (var acc in emailSettings)
            {
                if (orderedCandidates.All(c => c.EmailId != acc.EmailId))
                    orderedCandidates.Add(acc);
            }
        }
        else if (orderedCandidates.Count == 1)
        {
            var backup = emailSettings.FirstOrDefault(e => e.EmailId != orderedCandidates[0].EmailId);
            if (backup != null) orderedCandidates.Add(backup);
        }

        if (orderedCandidates.Count == 0)
            return new EmailSendResult(false, false, false, "No active SMTP email account configured in BSS_EMAIL_SETTINGS.");

        var host = await _settings.GetSettingValueAsync("Notifications:SmtpHost", "smtp.gmail.com", ct);
        var port = await _settings.GetIntSettingAsync("Notifications:SmtpPort", 587, ct);
        var useSsl = await _settings.GetBoolSettingAsync("Notifications:SmtpUseSsl", true, ct);
        var senderName = await _settings.GetSettingValueAsync("Notifications:SenderDisplayName", "BSS Automation", ct);

        string? lastError = null;
        for (int i = 0; i < orderedCandidates.Count; i++)
        {
            var account = orderedCandidates[i];
            var (ok, err) = await TrySendWithAccountAsync(account.EmailName, account.SmtpAuthenticatePassword, senderName, host, port, useSsl, filteredRequest, ct);
            if (ok)
                return new EmailSendResult(true, i > 0, false, null, account.EmailName);

            lastError = $"{account.EmailName}: {err}";
            _logger.LogWarning("SMTP account {Email} failed ({Err}); checking next candidate if available.", account.EmailName, err);
        }

        return new EmailSendResult(false, orderedCandidates.Count > 1, false, lastError ?? "No valid SMTP account.");
    }

    private static async Task<(bool Ok, string? Error)> TrySendWithAccountAsync(
        string username,
        string password,
        string senderName,
        string host,
        int port,
        bool useSsl,
        EmailSendRequest request,
        CancellationToken ct)
    {
        try
        {
            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(senderName, username));

            var toList = request.To.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (toList.Count == 0)
                return (false, "No valid To recipient specified.");

            foreach (var addr in toList) message.To.Add(MailboxAddress.Parse(addr));

            foreach (var cc in request.Cc.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).Distinct(StringComparer.OrdinalIgnoreCase))
                message.Cc.Add(MailboxAddress.Parse(cc));

            message.Subject = request.Subject;

            var builder = new BodyBuilder { HtmlBody = request.HtmlBody };
            if (request.Attachments != null)
            {
                foreach (var att in request.Attachments)
                    builder.Attachments.Add(att.FileName, att.Content, ContentType.Parse(att.ContentType));
            }
            message.Body = builder.ToMessageBody();

            using var smtp = new SmtpClient();
            var secure = useSsl ? SecureSocketOptions.StartTlsWhenAvailable : SecureSocketOptions.Auto;
            await smtp.ConnectAsync(host, port, secure, ct);
            await smtp.AuthenticateAsync(username, password, ct);
            await smtp.SendAsync(new SmtpSendRequest(message), ct);
            await smtp.DisconnectAsync(true, ct);
            return (true, null);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }
}
