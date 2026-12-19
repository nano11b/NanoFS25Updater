using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace NanoFS25Updater.Core;

public static partial class CommunityText
{
    public const int MaxTitle = 180;
    public const int MaxBody = 4000;

    public static string Sanitize(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        var text = value.Replace('\0', ' ');
        text = ScriptOrStyle().Replace(text, " ");
        text = Tags().Replace(text, " ");
        text = WebUtility.HtmlDecode(text);
        text = Tags().Replace(text, " ");
        var builder = new StringBuilder(text.Length);
        foreach (var ch in text)
        {
            if (char.IsControl(ch) && ch is not ('\n' or '\r' or '\t')) continue;
            builder.Append(ch == '\t' ? ' ' : ch);
        }
        text = Whitespace().Replace(builder.ToString(), " ").Trim();
        if (text.Contains("javascript:", StringComparison.OrdinalIgnoreCase)
            || text.Contains("data:text/html", StringComparison.OrdinalIgnoreCase))
            text = text.Replace("javascript:", "", StringComparison.OrdinalIgnoreCase);
        return text.Length <= maxLength ? text : text[..maxLength].TrimEnd() + "…";
    }

    public static string Title(string? value) => Sanitize(value, MaxTitle);
    public static string Body(string? value) => Sanitize(value, MaxBody);

    [GeneratedRegex(@"<(script|style)[\s\S]*?</\1>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 250)]
    private static partial Regex ScriptOrStyle();

    [GeneratedRegex(@"</?[A-Za-z][^>]*>", RegexOptions.CultureInvariant, 250)]
    private static partial Regex Tags();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Whitespace();
}
