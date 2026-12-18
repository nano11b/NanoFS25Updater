using System.Diagnostics;
using NanoFS25Updater.Core;

namespace NanoFS25Updater.UnitTests;

public sealed class BandwidthGateTests
{
    [Fact]
    public void DisabledGateDoesNotBlock()
    {
        var gate = new BandwidthGate(0);
        Assert.False(gate.Enabled);
        var task = gate.WaitAsync(1_000_000, CancellationToken.None);
        Assert.True(task.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task EnabledGateAllowsBurstThenThrottles()
    {
        var gate = new BandwidthGate(64); // 64 KiB/s
        Assert.True(gate.Enabled);
        var clock = Stopwatch.StartNew();
        // First 64 KiB should consume the initial bucket without waiting.
        await gate.WaitAsync(64 * 1024, CancellationToken.None);
        Assert.True(clock.ElapsedMilliseconds < 200);
        // Next 64 KiB requires roughly one second of refill.
        await gate.WaitAsync(64 * 1024, CancellationToken.None);
        Assert.True(clock.ElapsedMilliseconds >= 700, $"Expected throttle delay, elapsed {clock.ElapsedMilliseconds}ms");
    }

    [Fact]
    public void RangeCapabilityRemembersNegativeVerdict()
    {
        var ranges = new RangeCapability();
        Assert.Null(ranges.Supported);
        ranges.Observe(true);
        Assert.True(ranges.Supported);
        ranges.Observe(false);
        Assert.False(ranges.Supported);
        ranges.Observe(true);
        Assert.False(ranges.Supported);
    }
}
