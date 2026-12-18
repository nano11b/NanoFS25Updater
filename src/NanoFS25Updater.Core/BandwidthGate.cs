using System.Diagnostics;

namespace NanoFS25Updater.Core;

/// <summary>
/// Shared token-bucket bandwidth limiter for concurrent downloads.
/// Pass one instance to every active transfer so the global KiB/s cap is respected.
/// </summary>
public sealed class BandwidthGate
{
    private readonly object _gate = new();
    private readonly double _bytesPerSecond;
    private double _tokens;
    private long _lastTicks = Stopwatch.GetTimestamp();

    public BandwidthGate(int limitKiBPerSecond)
    {
        _bytesPerSecond = limitKiBPerSecond <= 0 ? 0 : limitKiBPerSecond * 1024.0;
        _tokens = _bytesPerSecond;
    }

    public bool Enabled => _bytesPerSecond > 0;

    public async Task WaitAsync(int bytes, CancellationToken token)
    {
        if (!Enabled || bytes <= 0) return;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            TimeSpan delay;
            lock (_gate)
            {
                Refill();
                if (_tokens >= bytes)
                {
                    _tokens -= bytes;
                    return;
                }
                var need = bytes - _tokens;
                delay = TimeSpan.FromSeconds(Math.Clamp(need / _bytesPerSecond, 0.001, 2.0));
            }
            await Task.Delay(delay, token);
        }
    }

    private void Refill()
    {
        long now = Stopwatch.GetTimestamp();
        double elapsed = (now - _lastTicks) / (double)Stopwatch.Frequency;
        _lastTicks = now;
        if (elapsed <= 0) return;
        _tokens = Math.Min(_bytesPerSecond, _tokens + elapsed * _bytesPerSecond);
    }
}
