namespace BSS.Business.Services;

/// <summary>
/// Centralized whitelist normalization & enforcement for outbound SMS and Email notifications.
/// </summary>
public static class NotificationSafetyGuard
{
    public static IReadOnlyList<string> SplitList(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return [];
        return raw.Split([',', ';', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static string NormalizePhoneComparable(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return string.Empty;
        var digits = new string(phone.Where(char.IsDigit).ToArray());
        if (digits.StartsWith("880", StringComparison.Ordinal) && digits.Length == 13)
            return digits[2..]; // 8801XXXXXXXXX -> 01XXXXXXXXX
        if (digits.StartsWith("0", StringComparison.Ordinal) && digits.Length == 11)
            return digits;
        if (digits.Length == 10 && digits.StartsWith("1", StringComparison.Ordinal))
            return "0" + digits;
        return digits;
    }

    public static bool IsSmsAllowed(string recipient, string? whitelistCsv)
    {
        var allowed = SplitList(whitelistCsv);
        if (allowed.Count == 0 || string.IsNullOrWhiteSpace(recipient)) return false;

        var target = NormalizePhoneComparable(recipient);
        if (string.IsNullOrEmpty(target)) return false;

        return allowed.Any(entry =>
            string.Equals(NormalizePhoneComparable(entry), target, StringComparison.Ordinal));
    }

    public static bool IsEmailAllowed(string recipient, string? whitelistCsv)
    {
        var allowed = SplitList(whitelistCsv);
        if (allowed.Count == 0 || string.IsNullOrWhiteSpace(recipient)) return false;

        var trimmed = recipient.Trim();
        return allowed.Any(entry =>
            string.Equals(entry.Trim(), trimmed, StringComparison.OrdinalIgnoreCase));
    }

    public static IReadOnlyList<string> FilterAllowedEmails(IEnumerable<string> recipients, string? whitelistCsv)
    {
        return recipients
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Select(r => r.Trim())
            .Where(r => IsEmailAllowed(r, whitelistCsv))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
