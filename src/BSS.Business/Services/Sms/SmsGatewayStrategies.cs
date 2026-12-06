using System.Text;
using System.Text.Json;
using System.Web;
using BSS.Domain.Entities;
using BSS.Domain.Enums;
using BSS.Domain.Interfaces;
using BSS.Domain.Models;

namespace BSS.Business.Services.Sms;

public static class SmsResponseParser
{
    public static SmsSendResult Parse(string providerName, int httpStatusCode, bool isSuccessHttp, string rawBody, string successMarker)
    {
        if (string.IsNullOrWhiteSpace(rawBody))
        {
            return new SmsSendResult(
                isSuccessHttp,
                false,
                null,
                isSuccessHttp ? successMarker : $"HTTP {httpStatusCode}",
                isSuccessHttp ? 0 : httpStatusCode,
                providerName);
        }

        try
        {
            using var doc = JsonDocument.Parse(rawBody);
            var root = doc.RootElement;

            if (root.TryGetProperty("error", out var errProp) && errProp.TryGetInt32(out var errCode))
            {
                string? requestId = null;
                if (root.TryGetProperty("data", out var dataProp) && dataProp.ValueKind == JsonValueKind.Object &&
                    dataProp.TryGetProperty("request_id", out var reqProp))
                {
                    requestId = reqProp.ToString();
                }
                var msg = errCode == 0
                    ? successMarker
                    : (root.TryGetProperty("msg", out var m) ? m.ToString() : rawBody);
                return new SmsSendResult(errCode == 0, false, requestId, msg, errCode, providerName);
            }

            if (root.TryGetProperty("message", out var msgProp))
            {
                var isErr = root.TryGetProperty("isError", out var isErrProp) && isErrProp.ValueKind == JsonValueKind.True;
                var code = root.TryGetProperty("errorCode", out var codeProp) && codeProp.TryGetInt32(out var c) ? c : 0;
                var ids = root.TryGetProperty("insertedSmsIds", out var idsProp) ? idsProp.ToString() : null;
                return new SmsSendResult(!isErr && isSuccessHttp, false, ids, msgProp.ToString(), code, providerName);
            }
        }
        catch (JsonException)
        {
        }

        return new SmsSendResult(
            isSuccessHttp,
            false,
            null,
            isSuccessHttp ? successMarker : rawBody,
            isSuccessHttp ? 0 : httpStatusCode,
            providerName);
    }
}

public class AlphaNetGatewayStrategy : ISmsGatewayStrategy
{
    private readonly IHttpClientFactory _httpFactory;
    private readonly ISettingsService _settings;

    public AlphaNetGatewayStrategy(IHttpClientFactory httpFactory, ISettingsService settings)
    {
        _httpFactory = httpFactory;
        _settings = settings;
    }

    public string ProviderName => "AlphaNet";

    public bool CanHandle(BssSmsGatewaySetup gateway)
        => gateway.GateWayType == (int)SmsGatewayType.AlphaNet ||
           (!string.IsNullOrWhiteSpace(gateway.Url) && gateway.Url.Contains("sms.net.bd", StringComparison.OrdinalIgnoreCase)) ||
           (!string.IsNullOrWhiteSpace(gateway.Attribute1) && gateway.Attribute1.Contains("Alpha", StringComparison.OrdinalIgnoreCase));

    public async Task<SmsSendResult> SendAsync(BssSmsGatewaySetup gateway, string recipient, string message, CancellationToken ct = default)
    {
        var timeoutSec = await _settings.GetIntSettingAsync("Sms:HttpTimeoutSeconds", 20, ct);
        var successMarker = await _settings.GetSettingValueAsync("DueAlert:SuccessMarker", "Success!", ct);

        using var client = _httpFactory.CreateClient("SmsGateway");
        client.Timeout = TimeSpan.FromSeconds(timeoutSec);

        var values = new Dictionary<string, string>
        {
            ["api_key"] = gateway.ApiToken ?? string.Empty,
            ["msg"] = message,
            ["to"] = recipient
        };

        if (gateway.MaskType == (int)MaskingType.Masking && !string.IsNullOrWhiteSpace(gateway.Sid) && gateway.Sid != "--")
            values["sender_id"] = gateway.Sid;

        using var response = await client.PostAsync(gateway.Url, new FormUrlEncodedContent(values), ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        if (body.Contains("Invalid Sender ID", StringComparison.OrdinalIgnoreCase) && values.Remove("sender_id"))
        {
            using var retryResponse = await client.PostAsync(gateway.Url, new FormUrlEncodedContent(values), ct);
            body = await retryResponse.Content.ReadAsStringAsync(ct);
            return SmsResponseParser.Parse(ProviderName, (int)retryResponse.StatusCode, retryResponse.IsSuccessStatusCode, body, successMarker);
        }

        return SmsResponseParser.Parse(ProviderName, (int)response.StatusCode, response.IsSuccessStatusCode, body, successMarker);
    }
}

public class SslWirelessGatewayStrategy : ISmsGatewayStrategy
{
    private readonly IHttpClientFactory _httpFactory;
    private readonly ISettingsService _settings;

    public SslWirelessGatewayStrategy(IHttpClientFactory httpFactory, ISettingsService settings)
    {
        _httpFactory = httpFactory;
        _settings = settings;
    }

    public string ProviderName => "SSLWireless";

    public bool CanHandle(BssSmsGatewaySetup gateway)
        => gateway.GateWayType == (int)SmsGatewayType.SslWirelessApiToken;

    public async Task<SmsSendResult> SendAsync(BssSmsGatewaySetup gateway, string recipient, string message, CancellationToken ct = default)
    {
        var timeoutSec = await _settings.GetIntSettingAsync("Sms:HttpTimeoutSeconds", 20, ct);
        var successMarker = await _settings.GetSettingValueAsync("DueAlert:SuccessMarker", "Success!", ct);
        var domain = await _settings.GetSettingValueAsync("Sms:SslWirelessDomain", "https://smsplus.sslwireless.com", ct);

        var numbers = recipient.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        var csmsId = $"{DateTime.UtcNow:yyyyMMddHHmmss}_{Guid.NewGuid():N}"[..21];

        string url;
        Dictionary<string, object> payload;
        if (numbers.Count > 1)
        {
            url = $"{domain.TrimEnd('/')}/api/v3/send-sms/bulk";
            payload = new Dictionary<string, object>
            {
                ["api_token"] = gateway.ApiToken ?? string.Empty,
                ["sid"] = gateway.Sid ?? string.Empty,
                ["msisdn"] = numbers,
                ["sms"] = message,
                ["batch_csms_id"] = csmsId
            };
        }
        else
        {
            url = $"{domain.TrimEnd('/')}/api/v3/send-sms";
            payload = new Dictionary<string, object>
            {
                ["api_token"] = gateway.ApiToken ?? string.Empty,
                ["sid"] = gateway.Sid ?? string.Empty,
                ["msisdn"] = recipient,
                ["sms"] = message,
                ["csms_id"] = csmsId
            };
        }

        using var client = _httpFactory.CreateClient("SmsGateway");
        client.Timeout = TimeSpan.FromSeconds(timeoutSec);
        using var content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        using var response = await client.PostAsync(url, content, ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        return SmsResponseParser.Parse(ProviderName, (int)response.StatusCode, response.IsSuccessStatusCode, body, successMarker);
    }
}

public class RtComGatewayStrategy : ISmsGatewayStrategy
{
    private readonly IHttpClientFactory _httpFactory;
    private readonly ISettingsService _settings;

    public RtComGatewayStrategy(IHttpClientFactory httpFactory, ISettingsService settings)
    {
        _httpFactory = httpFactory;
        _settings = settings;
    }

    public string ProviderName => "RTCom";

    public bool CanHandle(BssSmsGatewaySetup gateway)
        => gateway.GateWayType == (int)SmsGatewayType.RtCommunications;

    public async Task<SmsSendResult> SendAsync(BssSmsGatewaySetup gateway, string recipient, string message, CancellationToken ct = default)
    {
        var timeoutSec = await _settings.GetIntSettingAsync("Sms:HttpTimeoutSeconds", 20, ct);
        var successMarker = await _settings.GetSettingValueAsync("DueAlert:SuccessMarker", "Success!", ct);
        var baseUrl = string.IsNullOrWhiteSpace(gateway.Url)
            ? await _settings.GetSettingValueAsync("Sms:RtComBaseUrl", "https://api.rtcom.xyz/onetomany", ct)
            : gateway.Url;

        var contacts = string.Join("+", recipient.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        var encodedMsg = HttpUtility.UrlEncode(message);
        var separator = baseUrl.Contains('?') ? "&" : "?";
        var fullUrl = $"{baseUrl}{separator}acode={HttpUtility.UrlEncode(gateway.UserId)}&api_key={HttpUtility.UrlEncode(gateway.ApiToken)}&senderid={HttpUtility.UrlEncode(gateway.Sid)}&type=text&msg={encodedMsg}&contacts={contacts}&transactionType=T&contentID=";

        using var client = _httpFactory.CreateClient("SmsGateway");
        client.Timeout = TimeSpan.FromSeconds(timeoutSec);
        using var response = await client.GetAsync(fullUrl, ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        return SmsResponseParser.Parse(ProviderName, (int)response.StatusCode, response.IsSuccessStatusCode, body, successMarker);
    }
}

public class UserBasedGatewayStrategy : ISmsGatewayStrategy
{
    private readonly IHttpClientFactory _httpFactory;
    private readonly ISettingsService _settings;

    public UserBasedGatewayStrategy(IHttpClientFactory httpFactory, ISettingsService settings)
    {
        _httpFactory = httpFactory;
        _settings = settings;
    }

    public string ProviderName => "UserBased";

    public bool CanHandle(BssSmsGatewaySetup gateway)
        => gateway.GateWayType == (int)SmsGatewayType.UserBased &&
           (string.IsNullOrWhiteSpace(gateway.Url) || !gateway.Url.Contains("sms.net.bd", StringComparison.OrdinalIgnoreCase));

    public async Task<SmsSendResult> SendAsync(BssSmsGatewaySetup gateway, string recipient, string message, CancellationToken ct = default)
    {
        var timeoutSec = await _settings.GetIntSettingAsync("Sms:HttpTimeoutSeconds", 20, ct);
        var successMarker = await _settings.GetSettingValueAsync("DueAlert:SuccessMarker", "Success!", ct);
        var baseUrl = gateway.Url ?? string.Empty;
        var sep = baseUrl.EndsWith('?') || baseUrl.EndsWith('&') ? string.Empty : (baseUrl.Contains('?') ? "&" : "?");
        var fullUrl = $"{baseUrl}{sep}userId={HttpUtility.UrlEncode(gateway.UserId)}&password={HttpUtility.UrlEncode(gateway.Password)}&smsText={HttpUtility.UrlEncode(message)}&commaSeperatedReceiverNumbers={HttpUtility.UrlEncode(recipient)}";

        using var client = _httpFactory.CreateClient("SmsGateway");
        client.Timeout = TimeSpan.FromSeconds(timeoutSec);
        using var response = await client.GetAsync(fullUrl, ct);
        var body = await response.Content.ReadAsStringAsync(ct);

        return SmsResponseParser.Parse(ProviderName, (int)response.StatusCode, response.IsSuccessStatusCode, body, successMarker);
    }
}
