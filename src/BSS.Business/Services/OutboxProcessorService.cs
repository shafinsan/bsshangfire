using System.Text.Json;
using BSS.Domain.Entities;
using BSS.Domain.Enums;
using BSS.Domain.Interfaces;
using BSS.Domain.Models;

namespace BSS.Business.Services;

public class OutboxProcessorService : IOutboxProcessorService
{
    private readonly IOutboxRepository _outboxRepo;
    private readonly IAttendanceRepository _attendanceRepo;
    private readonly ISmsNotificationService _smsService;
    private readonly IEmailService _emailService;
    private readonly ISettingsService _settings;

    public OutboxProcessorService(
        IOutboxRepository outboxRepo,
        IAttendanceRepository attendanceRepo,
        ISmsNotificationService smsService,
        IEmailService emailService,
        ISettingsService settings)
    {
        _outboxRepo = outboxRepo;
        _attendanceRepo = attendanceRepo;
        _smsService = smsService;
        _emailService = emailService;
        _settings = settings;
    }

    public async Task<int> ProcessPendingBatchAsync(CancellationToken ct = default)
    {
        var batchSize = await _settings.GetIntSettingAsync("System:OutboxBatchSize", 100, ct);
        var items = await _outboxRepo.DequeuePendingBatchAsync(batchSize, DateTime.UtcNow, ct);
        int processed = 0;

        foreach (var item in items)
        {
            if (item.Channel == NotificationChannel.Sms)
            {
                var res = await _smsService.SendSmsAsync(new SmsSendRequest(
                    item.Recipient,
                    item.Body,
                    item.Subject ?? "Notification",
                    item.OutboxId.ToString(),
                    item.IdempotencyKey), ct);

                var status = res.Success ? (res.IsDryRun ? OutboxStatus.DryRun : OutboxStatus.Sent) : OutboxStatus.Failed;
                DateTime? nextRetry = status == OutboxStatus.Failed
                    ? DateTime.UtcNow.AddSeconds(Math.Pow(2, item.RetryCount + 1) * 15)
                    : null;

                await _outboxRepo.MarkCompletedAsync(item.OutboxId, status, res.Success ? null : res.ResponseMessage, nextRetry, ct);

                // Also write to BSS_SMS_HISTORY when punch SMS originates from Attendance
                if (!string.IsNullOrWhiteSpace(item.MetadataJson) && item.MetadataJson.Contains("PunchSms", StringComparison.Ordinal))
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(item.MetadataJson);
                        if (doc.RootElement.TryGetProperty("EnrollmentNumber", out var enrollProp))
                        {
                            await _attendanceRepo.LogPunchSmsHistoryAsync(new BssSmsHistory
                            {
                                SentTo = enrollProp.GetString() ?? item.Recipient,
                                SmsSubject = item.Subject ?? "Attendance",
                                SmsContent = item.Body.Length > 200 ? item.Body[..200] : item.Body,
                                IsSend = res.Success,
                                SendCount = res.Success ? 1 : 0,
                                Status = res.Success ? 200 : (res.ErrorCode ?? 500),
                                StatusText = res.ResponseMessage?.Length > 200 ? res.ResponseMessage[..200] : res.ResponseMessage,
                                ErrorCode = res.ErrorCode,
                                Attribute1 = item.Recipient,
                                Attribute2 = res.IsDryRun ? "DryRun" : res.GatewayUsed,
                                CreationDate = DateTime.Today
                            }, ct);
                        }
                    }
                    catch
                    {
                    }
                }
            }
            else
            {
                var emailRes = await _emailService.SendEmailAsync(new EmailSendRequest(
                    item.Recipient.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
                    [],
                    item.Subject ?? "BSS Notification",
                    item.Body), ct);

                var status = emailRes.Success ? (emailRes.IsDryRun ? OutboxStatus.DryRun : OutboxStatus.Sent) : OutboxStatus.Failed;
                DateTime? nextRetry = status == OutboxStatus.Failed
                    ? DateTime.UtcNow.AddSeconds(Math.Pow(2, item.RetryCount + 1) * 15)
                    : null;
                await _outboxRepo.MarkCompletedAsync(item.OutboxId, status, emailRes.ErrorMessage, nextRetry, ct);
            }

            processed++;
        }

        return processed;
    }

    public Task<PagedResult<OutboxItemDto>> GetOutboxItemsAsync(OutboxStatus? status, int page, int pageSize, CancellationToken ct = default)
        => _outboxRepo.GetOutboxItemsAsync(status, page, pageSize, ct);

    public async Task<bool> RetryOutboxItemAsync(long outboxId, CancellationToken ct = default)
    {
        await _outboxRepo.MarkCompletedAsync(outboxId, OutboxStatus.Pending, null, DateTime.UtcNow, ct);
        return true;
    }
}
