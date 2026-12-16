using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using NanoFS25Updater.Core;

namespace NanoFS25Updater.Infrastructure;

public sealed record ReleaseSettings(Uri? Manifest = null, string Channel = "stable", bool AutoCheck = true);
public sealed record Release(string Product, string Version, string Channel, string Notes, Uri Installer, string Sha256);
public sealed partial class ApplicationUpdates(AppState state, ServerHttp http, TransferClient transfer)
{
    public static string CurrentVersion => typeof(ApplicationUpdates).Assembly.GetName().Version!.ToString(3);
    private sealed record Envelope(string Payload, string Signature);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public string TrustKey => Path.Combine(state.DirectoryPath, "release-public.pem");

    public async Task<Release?> CheckAsync(ReleaseSettings settings, CancellationToken token)
    {
        if (settings.Manifest is null) throw new UpdaterException("No Seven Labs application update source has been configured.");
        RequireHttps(settings.Manifest);
        EnsureTrustAnchor();
        var bytes = await http.ReadAsync(settings.Manifest, 256 * 1024, token);
        return Verify(bytes, ReleaseTrust.PublicKeyPem, settings.Channel, CurrentVersion);
    }

    private void EnsureTrustAnchor()
    {
        FileSafety.RejectLinks(TrustKey);
        Directory.CreateDirectory(state.DirectoryPath);
        var expected = ReleaseTrust.PublicKeyPem.Replace("\r\n", "\n").Trim() + "\n";
        if (File.Exists(TrustKey))
        {
            if (new FileInfo(TrustKey).Length > 16 * 1024)
                throw new UpdaterException("The local release public key file is invalid.");
            var existing = File.ReadAllText(TrustKey).Replace("\r\n", "\n").Trim() + "\n";
            if (existing == expected) return;
        }
        File.WriteAllText(TrustKey, expected);
    }

    public static Release? Verify(byte[] document, string publicKey, string channel, string currentVersion)
    {
        try
        {
            var envelope = JsonSerializer.Deserialize<Envelope>(document, Json) ?? throw new FormatException();
            byte[] payload = Convert.FromBase64String(envelope.Payload);
            byte[] signature = Convert.FromBase64String(envelope.Signature);
            using var rsa = RSA.Create();
            if (!publicKey.TrimStart().StartsWith("-----BEGIN PUBLIC KEY-----", StringComparison.Ordinal))
                throw new UpdaterException("Use the trusted RSA public key in SubjectPublicKeyInfo PEM format.");
            rsa.ImportFromPem(publicKey);
            if (rsa.KeySize < 3072 || !rsa.VerifyData(payload, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pss))
                throw new UpdaterException("The application update signature could not be verified.");
            var release = JsonSerializer.Deserialize<Release>(payload, Json) ?? throw new FormatException();
            if (release.Product != "NanoFS25Updater" || release.Channel != channel || channel is not ("stable" or "beta")
                || release.Sha256 is not { Length: 64 } || !release.Sha256.All(Uri.IsHexDigit)
                || release.Notes is not { Length: <= 24_000 } || release.Installer is null
                || !release.Installer.AbsolutePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                throw new UpdaterException("The signed application release is invalid for this product or channel.");
            RequireHttps(release.Installer);
            if (channel == "stable" && release.Version.Split('+')[0].Contains('-'))
                throw new UpdaterException("A preview version was supplied on the stable channel.");
            return CompareVersions(release.Version, currentVersion) > 0 ? release : null;
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or JsonException or ArgumentException or InvalidOperationException)
        {
            throw new UpdaterException("The application release metadata or verification key could not be read.");
        }
    }

    public async Task<string> DownloadAsync(ReleaseSettings settings, Release approved, IProgress<TransferProgress>? progress, CancellationToken token)
    {
        var current = await CheckAsync(settings, token);
        if (current != approved) throw new UpdaterException("The signed release changed. Review the new release before installing.");
        var file = Path.Combine(state.DirectoryPath, "app-updates", "NanoFS25Updater-" + approved.Sha256 + ".exe");
        await transfer.DownloadAsync(approved.Installer, file, approved.Sha256, 750 * 1024 * 1024, new(), progress, "Application update", token, signedApplicationRelease: true);
        if (!approved.Sha256.Equals(await ModInventory.Sha256Async(file, token), StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(file);
            throw new UpdaterException("The application installer failed SHA-256 verification.");
        }
        return file;
    }

    private static void RequireHttps(Uri uri)
    {
        if (!uri.IsAbsoluteUri || uri.Scheme != "https" || uri.UserInfo.Length != 0 || uri.Fragment.Length != 0)
            throw new UpdaterException("Application updates require HTTPS endpoints without embedded credentials.");
    }

    private static int CompareVersions(string left, string right)
    {
        var a = Parse(left);
        var b = Parse(right);
        int ordered = a.Core.CompareTo(b.Core);
        if (ordered != 0) return ordered;
        if (a.Pre.Length == 0 || b.Pre.Length == 0) return b.Pre.Length.CompareTo(a.Pre.Length);
        for (int i = 0; i < Math.Min(a.Pre.Length, b.Pre.Length); i++)
        {
            var x = a.Pre[i];
            var y = b.Pre[i];
            bool numericX = x.All(char.IsAsciiDigit);
            bool numericY = y.All(char.IsAsciiDigit);
            if (numericX && numericY && x.Length != y.Length) return x.Length.CompareTo(y.Length);
            if (numericX != numericY) return numericX ? -1 : 1;
            var compare = string.CompareOrdinal(x, y);
            if (compare != 0) return compare;
        }
        return a.Pre.Length.CompareTo(b.Pre.Length);
    }

    private static (Version Core, string[] Pre) Parse(string version)
    {
        if (version is null || version.Length > 100 || !VersionPattern().IsMatch(version)) throw new FormatException();
        var parts = version.Split('+')[0].Split('-', 2);
        var prerelease = parts.Length > 1 ? parts[1].Split('.') : [];
        if (!Version.TryParse(parts[0], out var core) || prerelease.Any(p => p.Length > 1 && p[0] == '0' && p.All(char.IsAsciiDigit)))
            throw new FormatException();
        return (core, prerelease);
    }

    [GeneratedRegex(@"\A(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)(?:-[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?(?:\+[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex VersionPattern();
}
