using System.Net;

namespace NanoFS25Updater.Core;

public sealed class ServerHttp(HttpClient client)
{
    public static HttpClient Create() => new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false, UseCookies = false, AutomaticDecompression = DecompressionMethods.None,
        ConnectTimeout = TimeSpan.FromSeconds(10), PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        MaxConnectionsPerServer = 8
    }) { Timeout = Timeout.InfiniteTimeSpan };

    public async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(25));
        try { return await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token); }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { throw new IOException("The server did not respond in time."); }
        catch (HttpRequestException) { throw new IOException("The server connection could not be established."); }
    }

    public async Task<HttpResponseMessage> SendReleaseAsync(HttpRequestMessage request, CancellationToken token)
    {
        var origin = request.RequestUri!;
        if (origin.Scheme != "https" || origin.UserInfo.Length != 0) throw new UpdaterException("An insecure application download URL was refused.");
        var target = origin;
        for (int redirects = 0; redirects <= 3; redirects++)
        {
            using var get = new HttpRequestMessage(HttpMethod.Get, target);
            get.Headers.Range = request.Headers.Range;
            get.Headers.IfRange = request.Headers.IfRange;
            var response = await SendAsync(get, token);
            if (response.StatusCode is not (HttpStatusCode.Moved or HttpStatusCode.Redirect or HttpStatusCode.SeeOther
                or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect)) return response;
            var location = response.Headers.Location;
            response.Dispose();
            if (location is null || !Uri.TryCreate(target, location, out var next) || next.Scheme != "https"
                || next.UserInfo.Length != 0 || next.Fragment.Length != 0)
                throw new UpdaterException("An unsafe application-update redirect was refused.");
            bool same = origin.IdnHost == next.IdnHost && origin.Port == next.Port;
            bool github = origin.IdnHost == "github.com" && origin.IsDefaultPort && next.IsDefaultPort
                && next.IdnHost is "release-assets.githubusercontent.com" or "objects.githubusercontent.com";
            if (!same && !github) throw new UpdaterException("The application installer redirected to an untrusted host.");
            target = next;
        }
        throw new UpdaterException("The application installer exceeded the redirect limit.");
    }

    public async Task<byte[]> ReadAsync(Uri uri, int limit, CancellationToken token)
    {
        for (int attempt = 0; ; attempt++)
        {
            token.ThrowIfCancellationRequested();
            try { return await ReadOnceAsync(uri, limit, token); }
            catch (TransientHttpException ex) when (attempt >= 2)
            {
                // Preserve IOException so callers (desktop offline cache) can show the last good manifest.
                throw new IOException(ex.Message, ex);
            }
            catch (Exception ex) when (attempt < 2 && ex is IOException)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(300 * (1 << attempt)), token);
            }
        }
    }

    private static bool IsTransient(Exception error) => error is IOException
        || error is TransientHttpException;

    private async Task<byte[]> ReadOnceAsync(Uri uri, int limit, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        using var response = await SendAsync(request, token);
        if ((int)response.StatusCode is 408 or 429 or >= 500)
            throw new TransientHttpException((int)response.StatusCode);
        if (response.StatusCode != HttpStatusCode.OK)
            throw new UpdaterException($"The server returned HTTP {(int)response.StatusCode}.");
        if (response.Content.Headers.ContentLength > limit)
            throw new UpdaterException("The server response exceeded the permitted size.");
        using var bodyDeadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        bodyDeadline.CancelAfter(TimeSpan.FromSeconds(25));
        await using var input = await response.Content.ReadAsStreamAsync(bodyDeadline.Token);
        using var buffer = new MemoryStream();
        var chunk = new byte[32 * 1024];
        try
        {
            int read;
            while ((read = await input.ReadAsync(chunk, bodyDeadline.Token)) > 0)
            {
                if (buffer.Length + read > limit) throw new UpdaterException("The server response exceeded the permitted size.");
                buffer.Write(chunk, 0, read);
            }
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { throw new IOException("The server response timed out."); }
        return buffer.ToArray();
    }

    private sealed class TransientHttpException(int status) : IOException($"The server returned HTTP {status}.");
}
