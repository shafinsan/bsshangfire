using BSS.Domain.Interfaces;
using BSS.Domain.Models;
using Microsoft.Extensions.Logging;

namespace BSS.Business.Services.Sms;

public class SmsNotificationService : ISmsNotificationService
{
    private readonly IDueRepository _dueRepo;
    private readonly ISettingsService _settings;
    private readonly IEnumerable<ISmsGatewayStrategy> _strategies;
    private readonly ILogger<SmsNotificationService> _logger;

    public SmsNotificationService(
        IDueRepository dueRepo,
        ISettingsService settings,
        IEnumerable<ISmsGatewayStrategy> strategies,
        ILogger<SmsNotificationService> logger)
    {
        _dueRepo = dueRepo;
        _settings = settings;
        _strategies = strategies;
        _logger = logger;
    }

    public async Task<SmsSendResult> SendSmsAsync(SmsSendRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.RecipientNumber) || string.IsNullOrWhiteSpace(request.Message))
            return new SmsSendResult(false, false, null, "Recipient or message is empty.", 400, null);

        var dryRun = await _settings.GetBoolSettingAsync("Notifications:DryRunMode", true, ct);
        var successMarker = await _settings.GetSettingValueAsync("DueAlert:SuccessMarker", "Success!", ct);
        var gateway = await _dueRepo.GetActiveSmsGatewayAsync(ct);

        if (dryRun && !request.BypassDryRun)
        {
            var provider = gateway != null
                ? (_strategies.FirstOrDefault(s => s.CanHandle(gateway))?.ProviderName ?? "Unknown")
                : "DryRun-NoGateway";
            _logger.LogInformation("[DRY-RUN SMS] To={Recipient}, Gateway={Gateway}, Msg={Msg}", request.RecipientNumber, provider, request.Message);
            return new SmsSendResult(true, true, $"dryrun-{Guid.NewGuid():N}"[..16], successMarker, 0, provider);
        }

        var whitelistOnly = await _settings.GetBoolSettingAsync("Notifications:WhitelistOnlyMode", true, ct);
        if (whitelistOnly || request.BypassDryRun)
        {
            var whitelistCsv = await _settings.GetSettingValueAsync("Notifications:TestSmsRecipient", string.Empty, ct);
            if (!NotificationSafetyGuard.IsSmsAllowed(request.RecipientNumber, whitelistCsv))
            {
                _logger.LogWarning("Blocked outbound SMS to non-whitelisted number {Recipient} (WhitelistOnlyMode={Mode}, BypassDryRun={Bypass}).",
                    request.RecipientNumber, whitelistOnly, request.BypassDryRun);
                return new SmsSendResult(false, false, null, "Blocked by Notifications:WhitelistOnlyMode policy.", 403, null);
            }
        }

        if (gateway == null)
        {
            _logger.LogWarning("No active SMS gateway configured in BSS_SMS_GATEWAY_SETUP.");
            return new SmsSendResult(false, false, null, "No active SMS gateway found.", 503, null);
        }

        var strategy = _strategies.FirstOrDefault(s => s.CanHandle(gateway));
        if (strategy == null)
        {
            _logger.LogError("No SMS gateway strategy matched GateWayType={Type}, Url={Url}", gateway.GateWayType, gateway.Url);
            return new SmsSendResult(false, false, null, $"Unsupported gateway type {gateway.GateWayType}.", 501, null);
        }

        try
        {
            return await strategy.SendAsync(gateway, request.RecipientNumber.Trim(), request.Message, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "SMS dispatch failed via {Provider} to {Recipient}", strategy.ProviderName, request.RecipientNumber);
            return new SmsSendResult(false, false, null, ex.Message, 500, strategy.ProviderName);
        }
    }
}
