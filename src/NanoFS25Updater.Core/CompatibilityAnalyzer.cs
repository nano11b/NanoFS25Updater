namespace NanoFS25Updater.Core;

public static class CompatibilityKinds
{
    public const string Verified = "Verified";
    public const string Suspected = "Suspected";
}

public sealed record CompatibilityFinding(
    string Kind,
    string Severity,
    string FileName,
    string Title,
    string Detail,
    string Recommendation);

public sealed record CompatibilityReport(
    IReadOnlyList<CompatibilityFinding> Findings,
    string Summary)
{
    public int VerifiedCount => Findings.Count(f => f.Kind == CompatibilityKinds.Verified);
    public int SuspectedCount => Findings.Count(f => f.Kind == CompatibilityKinds.Suspected);
}

/// <summary>
/// Static compatibility checks from inventory, descriptors, and the current server list.
/// Does not claim script-conflict, performance, or gameplay detection.
/// </summary>
public static class CompatibilityAnalyzer
{
    public static CompatibilityReport Analyze(
        IReadOnlyList<ModComparison> comparisons,
        IReadOnlyList<ModDescriptorInfo> descriptors,
        string? installedGameVersion,
        string? serverGameVersion)
    {
        var findings = new List<CompatibilityFinding>();
        var byId = descriptors
            .Where(d => d.Valid)
            .GroupBy(d => d.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.OrdinalIgnoreCase);
        var present = new HashSet<string>(
            comparisons.Where(c => c.Local is { Fault: null }).Select(c => Path.GetFileNameWithoutExtension(c.FileName)),
            StringComparer.OrdinalIgnoreCase);

        foreach (var pair in byId.Where(p => p.Value.Length > 1))
        {
            findings.Add(new(CompatibilityKinds.Verified, HealthStatuses.RequiresAttention, pair.Value[0].FileName,
                "Duplicate mod identifier",
                $"{pair.Value.Length} local archives declare the identifier {pair.Key}.",
                "Keep one archive for this identifier. The updater does not delete personal mods automatically."));
        }

        foreach (var descriptor in descriptors)
        {
            if (!descriptor.Valid)
            {
                findings.Add(new(CompatibilityKinds.Verified, HealthStatuses.RequiresAttention, descriptor.FileName,
                    "Invalid descriptor", descriptor.Fault ?? "The archive descriptor could not be read.",
                    "Replace the archive with a valid ZIP. Archives are never rewritten by this check."));
                continue;
            }

            foreach (var dependency in descriptor.Dependencies)
            {
                if (!present.Contains(dependency))
                    findings.Add(new(CompatibilityKinds.Verified, HealthStatuses.RequiresAttention, descriptor.FileName,
                        "Missing declared dependency",
                        $"{descriptor.Title ?? descriptor.Id} declares {dependency}, which is not present in the current inventory.",
                        "Install the declared dependency ZIP or remove the dependent archive yourself."));
            }
        }

        foreach (var row in comparisons)
        {
            if (row.Status is ModStatus.InvalidArchive or ModStatus.Corrupted)
                findings.Add(new(CompatibilityKinds.Verified, HealthStatuses.RequiresAttention, row.FileName, row.Name,
                    row.State + ".", "Replace the damaged archive. Synchronization will not rewrite original ZIP bytes."));
            else if (row.Status is ModStatus.ChecksumMismatch)
                findings.Add(new(CompatibilityKinds.Verified, HealthStatuses.RequiresAttention, row.FileName, row.Name,
                    "The local archive checksum does not match the server copy.",
                    "Synchronize the server list after reviewing the difference."));
            else if (row.Status is ModStatus.Missing or ModStatus.Outdated or ModStatus.VersionMismatch)
                findings.Add(new(CompatibilityKinds.Verified, HealthStatuses.Warning, row.FileName, row.Name,
                    row.State + " for the selected server.",
                    "Use Check or Synchronize. This page does not download mods by itself."));
            else if (row.Status is ModStatus.PlatformDlc)
                findings.Add(new(CompatibilityKinds.Verified, HealthStatuses.Warning, row.FileName, row.Name,
                    "The server requires platform DLC that was not confirmed locally.",
                    "Install the DLC from the edition storefront. The updater does not bypass entitlements."));
            else if (row.Local is { Multiplayer: false } && row.Remote is not null)
                findings.Add(new(CompatibilityKinds.Suspected, HealthStatuses.Warning, row.FileName, row.Name,
                    "The descriptor marks multiplayer as unsupported.",
                    "Confirm with the mod author before joining. This is declared metadata, not a script analysis."));
        }

        if (!string.IsNullOrWhiteSpace(installedGameVersion) && !string.IsNullOrWhiteSpace(serverGameVersion)
            && !installedGameVersion.Equals(serverGameVersion, StringComparison.OrdinalIgnoreCase))
        {
            findings.Add(new(CompatibilityKinds.Suspected, HealthStatuses.Warning, "", "Game version difference",
                $"Installed {installedGameVersion} differs from the server-reported {serverGameVersion}.",
                "Update the game through its platform launcher. The updater does not patch game binaries."));
        }

        var summary = findings.Count == 0
            ? "No verified or suspected compatibility problems were found in the current inventory."
            : $"{findings.Count(f => f.Kind == CompatibilityKinds.Verified)} verified and {findings.Count(f => f.Kind == CompatibilityKinds.Suspected)} suspected finding(s). Script conflicts are not detected.";
        return new(findings, summary);
    }
}
