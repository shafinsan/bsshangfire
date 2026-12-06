using System.Text.RegularExpressions;
using BSS.Domain.Interfaces;

namespace BSS.Business.Services;

public partial class TemplateRenderer : ITemplateRenderer
{
    public string Render(string template, params object?[] args)
    {
        if (string.IsNullOrEmpty(template)) return string.Empty;
        if (args.Length == 0) return template;

        try
        {
            return string.Format(template, args);
        }
        catch (FormatException)
        {
            var result = template;
            for (int i = 0; i < args.Length; i++)
                result = result.Replace($"{{{i}}}", args[i]?.ToString() ?? string.Empty, StringComparison.Ordinal);
            return result;
        }
    }

    public string RenderNamed(string template, IReadOnlyDictionary<string, string?> values)
    {
        if (string.IsNullOrEmpty(template)) return string.Empty;
        return NamedTokenRegex().Replace(template, match =>
        {
            var key = match.Groups[1].Value;
            return values.TryGetValue(key, out var val) ? val ?? string.Empty : match.Value;
        });
    }

    [GeneratedRegex(@"\{([A-Za-z0-9_]+)\}")]
    private static partial Regex NamedTokenRegex();
}
