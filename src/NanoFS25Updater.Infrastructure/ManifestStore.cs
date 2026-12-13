using System.Security.Cryptography;
using System.Text;
using NanoFS25Updater.Core;

namespace NanoFS25Updater.Infrastructure;

public static class ManifestStore
{
    public static string PathFor(string dataDirectory, ServerProfile profile)
    {
        var origin = profile.BaseUrl.GetLeftPart(UriPartial.Authority);
        var bytes = Encoding.UTF8.GetBytes(profile.Id + "\n" + origin);
        var key = Convert.ToHexString(SHA256.HashData(bytes))[..24];
        return Path.Combine(dataDirectory, "manifests", key + ".json");
    }

    public static async Task<ServerSnapshot?> ReadAsync(string dataDirectory, ServerProfile profile, CancellationToken token = default)
    {
        try { return await JsonFile.ReadAsync<ServerSnapshot>(PathFor(dataDirectory, profile), token); }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or UpdaterException) { return null; }
    }

    public static Task WriteAsync(string dataDirectory, ServerProfile profile, ServerSnapshot snapshot, CancellationToken token = default) =>
        snapshot.ManifestAvailable ? JsonFile.WriteAsync(PathFor(dataDirectory, profile), snapshot, token) : Task.CompletedTask;
}
