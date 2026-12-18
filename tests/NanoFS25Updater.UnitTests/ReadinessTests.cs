using NanoFS25Updater.Core;

namespace NanoFS25Updater.UnitTests;

public sealed class ReadinessTests
{
    [Fact]
    public void EvaluatePrioritizesGameRunningAndSynchronizing()
    {
        Assert.Equal(ReadinessState.GameRunning, ReadinessLogic.Evaluate(true, true, true, false, false, false, true, true, false, false));
        Assert.Equal(ReadinessState.Synchronizing, ReadinessLogic.Evaluate(false, true, true, false, false, false, true, false, true, false));
    }

    [Fact]
    public void EvaluateMapsReadyUpdatesAndDlc()
    {
        Assert.Equal(ReadinessState.ReadyToPlay, ReadinessLogic.Evaluate(false, false, true, false, false, false, true, true, false, false));
        Assert.Equal(ReadinessState.UpdatesRequired, ReadinessLogic.Evaluate(false, false, true, false, false, false, true, false, true, false));
        Assert.Equal(ReadinessState.DlcRequired, ReadinessLogic.Evaluate(false, false, true, false, false, false, true, false, false, true));
        Assert.Equal(ReadinessState.ServerOffline, ReadinessLogic.Evaluate(false, false, true, false, true, false, false, false, false, false));
    }

    [Fact]
    public void SyncFailureToneIsErrorNotSuccess()
    {
        Assert.Equal(StatusTone.Error, ReadinessLogic.SyncTone("Synchronization failed"));
        Assert.Equal(StatusTone.Success, ReadinessLogic.SyncTone("Ready to play"));
    }
}
