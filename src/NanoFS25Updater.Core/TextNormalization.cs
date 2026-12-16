using System.Net;

namespace NanoFS25Updater.Core;

/// <summary>
/// Normalizes text that may arrive double-encoded from GIANTS HTML/XML feeds.
/// </summary>
public static class TextNormalization
{
    public static string? DecodeEntities(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.IndexOf('&') < 0) return value;
        var decoded = WebUtility.HtmlDecode(value);
        // A second pass covers double-encoded feeds such as &amp;#93; → &#93; → ].
        if (decoded.IndexOf('&') >= 0 && decoded.IndexOf(';', decoded.IndexOf('&')) > decoded.IndexOf('&'))
            decoded = WebUtility.HtmlDecode(decoded);
        return decoded;
    }
}
