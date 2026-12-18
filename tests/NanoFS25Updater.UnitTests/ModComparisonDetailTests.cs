using NanoFS25Updater.Core;

namespace NanoFS25Updater.UnitTests;

public sealed class ModComparisonDetailTests
{
    [Fact]
    public void NeedsAttentionCoversMissingAndChecksumIssues()
    {
        var missing = new ModComparison(new RemoteMod("a", "A", "1.0", "hash", FileName: "a.zip"), null, ModStatus.Missing);
        Assert.True(missing.NeedsAttention);
        Assert.Contains("not present", missing.Detail, StringComparison.OrdinalIgnoreCase);

        var ok = new ModComparison(
            new RemoteMod("b", "B", "1.0", "hash", FileName: "b.zip"),
            new LocalMod("b.zip", "B", "1.0", 10, 0, 0, "sha", "md5", null),
            ModStatus.UpToDate);
        Assert.False(ok.NeedsAttention);
        Assert.Contains("matches", ok.Detail, StringComparison.OrdinalIgnoreCase);
    }
}
