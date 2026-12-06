namespace NanoFS25Updater.Core;

public static class Comparison
{
    public static SyncPlan Build(ServerSnapshot server, IEnumerable<LocalMod> local, IReadOnlyDictionary<string, ManagedMod> managed, IReadOnlyDictionary<string, PlatformMod>? platform = null)
    {
        var inventory = local.ToDictionary(mod => mod.FileName, StringComparer.OrdinalIgnoreCase);
        var rows = new List<ModComparison>();
        foreach (var mod in server.Mods)
        {
            LocalMod? installed = null;
            if (mod.FileName is { } name && inventory.Remove(name, out var found)) installed = found;
            var sourceMatched = installed is not null && managed.TryGetValue(installed.FileName, out var record)
                && record.Sha256 == installed.Sha256 && record.ServerHash == mod.ServerHash && record.RemoteVersion == mod.Version;
            var status = mod.IsDlc && platform is not null && platform.TryGetValue(mod.Id, out var dlc)
                && string.Equals(dlc.Version, mod.Version, StringComparison.OrdinalIgnoreCase)
                && string.Equals(dlc.Hash, mod.ServerHash, StringComparison.OrdinalIgnoreCase)
                ? ModStatus.UpToDate : Compare(mod, installed);
            rows.Add(new(mod, installed, status, sourceMatched));
        }
        rows.AddRange(inventory.Values.Select(mod => new ModComparison(null, mod,
            server.ManifestAvailable && managed.TryGetValue(mod.FileName, out var previous)
                && previous.Sha256.Equals(mod.Sha256, StringComparison.OrdinalIgnoreCase)
                ? ModStatus.NoLongerRequired : ModStatus.Personal)));
        return new(server, rows);
    }

    public static ModStatus Compare(RemoteMod remote, LocalMod? local)
    {
        if (remote.IsDlc) return ModStatus.PlatformDlc;
        if (remote.FileName is null) return ModStatus.UnableToVerify;
        if (local is null) return ModStatus.Missing;
        if (local.Fault is { } fault) return fault;
        if (!local.Multiplayer) return ModStatus.VersionMismatch;
        if (remote.Version is { Length: > 0 } expected && !string.Equals(local.Version, expected, StringComparison.OrdinalIgnoreCase))
        {
            return Version.TryParse(local.Version, out var installedVersion)
                && Version.TryParse(expected, out var serverVersion) && installedVersion < serverVersion
                ? ModStatus.Outdated : ModStatus.VersionMismatch;
        }

        var hash = remote.Algorithm?.ToUpperInvariant() switch
        {
            "MD5" => local.Md5,
            "GIANTS-MD5" => local.GiantsHash,
            "SHA256" or "SHA-256" => local.Sha256,
            _ => null
        };
        if (hash is null || string.IsNullOrEmpty(remote.ServerHash)) return ModStatus.UnableToVerify;
        return remote.ServerHash.Equals(hash, StringComparison.OrdinalIgnoreCase) ? ModStatus.UpToDate : ModStatus.ChecksumMismatch;
    }
}

