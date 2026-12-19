using System.Text.RegularExpressions;

namespace NanoFS25Updater.Core;

public static partial class CommunityUrls
{
    public static bool TryHttpUrl(string? value, out Uri uri)
    {
        uri = null!;
        if (string.IsNullOrWhiteSpace(value)) return false;
        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var parsed)) return false;
        if (parsed.Scheme is not ("http" or "https") || parsed.UserInfo.Length != 0 || parsed.Fragment.Length != 0)
            return false;
        if (parsed.Host.Length == 0 || parsed.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase))
            return false;
        uri = parsed;
        return true;
    }

    public static string NormalizeOptionalUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        if (!TryHttpUrl(value, out var uri))
            throw new UpdaterException("Enter an HTTP or HTTPS address without credentials.");
        return uri.AbsoluteUri;
    }

    public static bool IsDiscordInvite(string? value)
    {
        if (!TryHttpUrl(value, out var uri) || uri.Scheme != "https") return false;
        var host = uri.IdnHost;
        if (host is not ("discord.gg" or "discord.com" or "www.discord.com" or "discordapp.com")) return false;
        if (host == "discord.gg") return InviteCode().IsMatch(uri.AbsolutePath.Trim('/'));
        var path = uri.AbsolutePath.Trim('/');
        return path.StartsWith("invite/", StringComparison.OrdinalIgnoreCase)
            && InviteCode().IsMatch(path["invite/".Length..]);
    }

    public static string NormalizeDiscordInvite(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        if (!IsDiscordInvite(value))
            throw new UpdaterException("Enter an HTTPS Discord invitation such as https://discord.gg/example.");
        return new Uri(value.Trim()).AbsoluteUri;
    }

    public static bool IsDiscordWebhook(string? value)
    {
        if (!TryHttpUrl(value, out var uri) || uri.Scheme != "https") return false;
        if (uri.IdnHost is not ("discord.com" or "discordapp.com" or "canary.discord.com" or "ptb.discord.com"))
            return false;
        return WebhookPath().IsMatch(uri.AbsolutePath);
    }

    public static string RedactWebhook(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        return IsDiscordWebhook(value) ? "https://discord.com/api/webhooks/[redacted]" : "[redacted]";
    }

    public static bool IsDiscordApplicationId(string? value) =>
        !string.IsNullOrWhiteSpace(value) && ApplicationId().IsMatch(value.Trim());

    public static bool IsAccentColor(string? value) =>
        string.IsNullOrWhiteSpace(value) || Accent().IsMatch(value.Trim());

    public static string NormalizeAccent(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        var color = value.Trim();
        if (!Accent().IsMatch(color))
            throw new UpdaterException("Community accent colors must be #RGB or #RRGGBB.");
        return color.ToUpperInvariant();
    }

    [GeneratedRegex(@"^[A-Za-z0-9-]{2,64}$", RegexOptions.CultureInvariant)]
    private static partial Regex InviteCode();

    [GeneratedRegex(@"^/api(?:/v\d+)?/webhooks/\d{5,30}/[A-Za-z0-9_-]{20,200}$", RegexOptions.CultureInvariant)]
    private static partial Regex WebhookPath();

    [GeneratedRegex(@"^\d{16,22}$", RegexOptions.CultureInvariant)]
    private static partial Regex ApplicationId();

    [GeneratedRegex(@"^#(?:[0-9A-Fa-f]{3}|[0-9A-Fa-f]{6})$", RegexOptions.CultureInvariant)]
    private static partial Regex Accent();
}
