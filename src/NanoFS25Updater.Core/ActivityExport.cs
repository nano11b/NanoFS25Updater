using System.Text;
using System.Text.RegularExpressions;

namespace NanoFS25Updater.Core;

public sealed record ActivityOperationSummary(
    DateTimeOffset Start,
    DateTimeOffset? End,
    string Category,
    string Result,
    string Actions,
    string? Error,
    string RecoveryStatus);

public static partial class ActivityExport
{
    public static string Sanitize(string? text)
    {
        var value = (text ?? "").ReplaceLineEndings(" ");
        value = UrlPattern().Replace(value, "[redacted-url]");
        value = SecretPattern().Replace(value, "[redacted]");
        value = PathPattern().Replace(value, "[path]");
        return value;
    }

    public static string BuildReport(IEnumerable<(DateTimeOffset Time, string Category, string Message)> events)
    {
        var builder = new StringBuilder();
        builder.AppendLine("NanoFS25Updater sanitized activity report");
        builder.AppendLine("Credentials, feed codes, and private URLs are omitted.");
        foreach (var row in events.OrderBy(e => e.Time))
        {
            builder.Append(row.Time.ToLocalTime().ToString("g"));
            builder.Append('\t');
            builder.Append(row.Category);
            builder.Append('\t');
            builder.AppendLine(Sanitize(row.Message));
        }
        return builder.ToString();
    }

    [GeneratedRegex(@"(?i)\bhttps?://\S+", RegexOptions.CultureInvariant, 200)]
    private static partial Regex UrlPattern();

    [GeneratedRegex(@"(?i)\b(?:code|token|password)\s*=\s*[^&\s]+", RegexOptions.CultureInvariant, 200)]
    private static partial Regex SecretPattern();

    [GeneratedRegex(@"(?i)[a-z]:[\\/][^\r\n]+", RegexOptions.CultureInvariant, 200)]
    private static partial Regex PathPattern();
}
