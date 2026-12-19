using System.Net;
using NanoFS25Updater.Core;

namespace NanoFS25Updater.Infrastructure;

public sealed class CommunityHttp(ServerHttp http)
{
    public async Task<byte[]> ReadAsync(Uri uri, int limit, CancellationToken token)
    {
        if (uri.Scheme is not ("http" or "https") || uri.UserInfo.Length != 0)
            throw new UpdaterException("The community address is invalid.");
        var target = uri;
        for (int redirects = 0; redirects <= 3; redirects++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, target);
            using var response = await http.SendAsync(request, token);
            if (response.StatusCode is HttpStatusCode.Moved or HttpStatusCode.Redirect or HttpStatusCode.SeeOther
                or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect)
            {
                var location = response.Headers.Location;
                if (location is null || !Uri.TryCreate(target, location, out var next)
                    || next.Scheme is not ("http" or "https") || next.UserInfo.Length != 0)
                    throw new UpdaterException("An unsafe community redirect was refused.");
                target = next;
                continue;
            }
            if (response.StatusCode != HttpStatusCode.OK)
                throw new UpdaterException($"The community service returned HTTP {(int)response.StatusCode}.");
            if (response.Content.Headers.ContentLength > limit)
                throw new UpdaterException("The community response exceeded the permitted size.");
            await using var input = await response.Content.ReadAsStreamAsync(token);
            using var buffer = new MemoryStream();
            var chunk = new byte[16 * 1024];
            int read;
            while ((read = await input.ReadAsync(chunk, token)) > 0)
            {
                if (buffer.Length + read > limit) throw new UpdaterException("The community response exceeded the permitted size.");
                buffer.Write(chunk, 0, read);
            }
            return buffer.ToArray();
        }
        throw new UpdaterException("The community service redirected too many times.");
    }
}

public sealed class HttpAnnouncementProvider(CommunityHttp http) : ICommunityAnnouncementProvider
{
    public string Name => "http-feed";

    public async Task<IReadOnlyList<CommunityAnnouncement>> FetchAsync(CommunityProfile community, CancellationToken token)
    {
        if (!CommunityUrls.TryHttpUrl(community.AnnouncementFeedUrl, out var uri)) return [];
        var bytes = await http.ReadAsync(uri, AnnouncementFeed.MaxBytes, token);
        return AnnouncementFeed.Parse(bytes, community.Id, community.Name, "community");
    }
}

public sealed class HttpEventProvider(CommunityHttp http) : ICommunityEventProvider
{
    public string Name => "http-feed";

    public async Task<IReadOnlyList<CommunityEvent>> FetchAsync(CommunityProfile community, CancellationToken token)
    {
        if (!CommunityUrls.TryHttpUrl(community.EventFeedUrl, out var uri)) return [];
        var bytes = await http.ReadAsync(uri, AnnouncementFeed.MaxBytes, token);
        return CommunityEvents.ParseFeed(bytes, community.Id);
    }
}

public sealed class LocalDirectoryProvider(Func<IReadOnlyList<DirectoryEntry>> source) : ICommunityDirectoryProvider
{
    public string Name => "local";
    public Task<IReadOnlyList<DirectoryEntry>> ListAsync(CancellationToken token) => Task.FromResult(source());
}
