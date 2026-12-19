using System.Buffers;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;

namespace NanoFS25Updater.Core;

public sealed record TransferReceipt(long Bytes, string? ETag, DateTimeOffset? LastModified, bool RangesSupported = false);

/// <summary>
/// Notes whether an origin accepted a safe Range resume (strong ETag + 206).
/// Used so pause/resume messaging never implies continuation when the server cannot honour it.
/// </summary>
public sealed class RangeCapability
{
    private int _supported; // 0 unknown, 1 yes, -1 no
    public bool? Supported => Volatile.Read(ref _supported) switch
    {
        1 => true,
        -1 => false,
        _ => null
    };

    public void Observe(bool rangesSupported)
    {
        // Once a host refuses ranges, keep that verdict for the sync session.
        if (rangesSupported)
            Interlocked.CompareExchange(ref _supported, 1, 0);
        else
            Volatile.Write(ref _supported, -1);
    }
}

/// <summary>
/// Builds stable resume keys for partial downloads. Prefer per-archive identity over whole-manifest fingerprints
/// so unrelated manifest edits do not discard valid .part files.
/// </summary>
public static class TransferKeys
{
    public static string ForArchive(Uri uri, string? serverHash, long? size)
    {
        var material = uri.AbsoluteUri + "\n" + (serverHash ?? "") + "\n" + (size?.ToString() ?? "");
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(material)))[..40];
    }
}

public sealed class TransferClient(ServerHttp http)
{
    private sealed record Partial(string Key, string ETag);

    public async Task<TransferReceipt> DownloadAsync(Uri uri, string destination, string key, long limit, DownloadOptions options,
        IProgress<TransferProgress>? progress, string name, CancellationToken token, bool signedApplicationRelease = false,
        BandwidthGate? bandwidth = null, RangeCapability? ranges = null)
    {
        if (uri.Scheme is not ("http" or "https") || uri.UserInfo.Length != 0)
            throw new UpdaterException("An unsupported download URL was refused.");
        FileSafety.RejectLinks(destination);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        int attempts = AdaptiveDownload.BoundedAttempts(options.RetryAttempts);
        for (int attempt = 0; ; attempt++)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                return await AttemptAsync(uri, destination, key, limit, options, progress, name, token,
                    signedApplicationRelease, bandwidth, ranges);
            }
            catch (IOException) when (attempt + 1 < attempts)
            {
                progress?.Report(new(name, $"Retrying ({attempt + 1}/{attempts - 1})"));
                await Task.Delay(AdaptiveDownload.RetryDelay(attempt, attempt), token);
            }
        }
    }

    private async Task<TransferReceipt> AttemptAsync(Uri uri, string destination, string key, long limit, DownloadOptions options,
        IProgress<TransferProgress>? progress, string name, CancellationToken token, bool signedApplicationRelease,
        BandwidthGate? bandwidth, RangeCapability? ranges)
    {
        string part = destination + ".part";
        string resumeFile = part + ".json";
        FileSafety.RejectLinks(part);
        Partial? resume;
        try { resume = await JsonFile.ReadAsync<Partial>(resumeFile, token); }
        catch (System.Text.Json.JsonException) { resume = null; }
        long offset = 0;
        EntityTagHeaderValue? validator = null;
        if (resume?.Key == key && File.Exists(part) && EntityTagHeaderValue.TryParse(resume.ETag, out var previous) && !previous.IsWeak)
        {
            offset = new FileInfo(part).Length;
            if (offset >= limit) offset = 0;
            validator = previous;
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        if (offset > 0)
        {
            request.Headers.Range = new RangeHeaderValue(offset, null);
            request.Headers.IfRange = new RangeConditionHeaderValue(validator!);
        }
        using var response = signedApplicationRelease ? await http.SendReleaseAsync(request, token) : await http.SendAsync(request, token);
        if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable && offset > 0)
        {
            File.Delete(resumeFile);
            File.Delete(part);
            throw new IOException("The server refused the saved download offset.");
        }
        if ((int)response.StatusCode is 408 or 429 or >= 500)
            throw new IOException($"The download server returned HTTP {(int)response.StatusCode}.");
        if (response.StatusCode is not (HttpStatusCode.OK or HttpStatusCode.PartialContent))
            throw new UpdaterException($"The download server returned HTTP {(int)response.StatusCode}.");
        if (response.Content.Headers.ContentType?.MediaType is "text/html" or "text/plain" or "application/json"
            || response.Content.Headers.ContentEncoding.Any(encoding => encoding != "identity"))
            throw new UpdaterException("The server did not return an archive download.");

        var etag = response.Headers.ETag;
        var contentRange = response.Content.Headers.ContentRange;
        long? total = response.Content.Headers.ContentLength;
        bool rangesSupported = false;
        if (response.StatusCode == HttpStatusCode.PartialContent)
        {
            if (offset == 0 || contentRange?.Unit != "bytes" || contentRange.From != offset || contentRange.Length is null
                || contentRange.To != contentRange.Length - 1 || (total is not null && total != contentRange.Length - offset)
                || !Equals(etag, validator))
            {
                File.Delete(resumeFile);
                File.Delete(part);
                ranges?.Observe(false);
                throw new IOException("The server returned an invalid partial response.");
            }
            total = contentRange.Length;
            rangesSupported = true;
            ranges?.Observe(true);
        }
        else
        {
            if (offset > 0)
            {
                // Origin ignored Range — drain the partial so pause/resume does not pretend continuation is safe.
                File.Delete(resumeFile);
                File.Delete(part);
                ranges?.Observe(false);
            }
            else if (response.Headers.AcceptRanges.Contains("bytes") && etag is { IsWeak: false })
            {
                rangesSupported = true;
                ranges?.Observe(true);
            }
            else
                ranges?.Observe(false);
            offset = 0;
            File.Delete(resumeFile);
            File.Delete(part);
        }
        if (total > limit) throw new UpdaterException("The download exceeds the permitted size.");
        var directory = Path.GetDirectoryName(destination)!;
        if (total is { } expected) FileSafety.RequireSpace(directory, expected - offset);
        using var output = new FileStream(part, offset > 0 ? FileMode.Append : FileMode.CreateNew, FileAccess.Write, FileShare.Read,
            128 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (etag is { IsWeak: false }) await JsonFile.WriteAsync(resumeFile, new Partial(key, etag.ToString()), token);
        var clock = Stopwatch.StartNew();
        long written = offset;
        var buffer = ArrayPool<byte>.Shared.Rent(128 * 1024);
        using var readDeadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        try
        {
            await using var input = await response.Content.ReadAsStreamAsync(token);
            double lastReport = -1;
            double ewma = 0;
            long sampleBytes = written;
            double sampleAt = 0;
            long recheckSpace = written;
            while (true)
            {
                readDeadline.CancelAfter(TimeSpan.FromSeconds(20));
                int count = await input.ReadAsync(buffer.AsMemory(), readDeadline.Token);
                readDeadline.CancelAfter(Timeout.InfiniteTimeSpan);
                if (count == 0) break;
                written += count;
                if (written > limit || written > total) throw new UpdaterException("The download exceeded its expected size.");
                if (written >= recheckSpace)
                {
                    FileSafety.RequireSpace(directory, count + 1024L * 1024);
                    recheckSpace = written + 64 * 1024 * 1024;
                }
                await output.WriteAsync(buffer.AsMemory(0, count), token);
                if (bandwidth is { Enabled: true })
                    await bandwidth.WaitAsync(count, token);
                else if (options.LimitKiBPerSecond > 0)
                {
                    double elapsedSoFar = clock.Elapsed.TotalSeconds;
                    var delay = (written - offset) / (1024.0 * options.LimitKiBPerSecond) - elapsedSoFar;
                    if (delay > 0) await Task.Delay(TimeSpan.FromSeconds(delay), token);
                }
                double elapsed = clock.Elapsed.TotalSeconds;
                if (elapsed - lastReport >= .25)
                {
                    double window = Math.Max(elapsed - sampleAt, 0.01);
                    double instant = (written - sampleBytes) / window;
                    ewma = ewma <= 0 ? instant : ewma * 0.72 + instant * 0.28;
                    sampleBytes = written;
                    sampleAt = elapsed;
                    progress?.Report(new(name, "Downloading", written, total, ewma));
                    lastReport = elapsed;
                }
            }
            if (written < 22 || (total is not null && written != total)) throw new IOException("The download ended before the archive was complete.");
            output.Flush(flushToDisk: true);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { throw new IOException("The download went idle."); }
        finally { ArrayPool<byte>.Shared.Return(buffer); }
        output.Close();
        File.Move(part, destination, overwrite: true);
        File.Delete(resumeFile);
        progress?.Report(new(name, "Downloaded", written, total, (written - offset) / Math.Max(clock.Elapsed.TotalSeconds, .01)));
        return new(written, etag?.ToString(), response.Content.Headers.LastModified, rangesSupported);
    }
}
