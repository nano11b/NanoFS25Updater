using System.IO.Pipes;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using NanoFS25Updater.Core;

namespace NanoFS25Updater.Infrastructure;

public sealed class DiscordCredentialStore(AppState state)
{
    private string WebhookPath => Path.Combine(state.DirectoryPath, "credentials", "discord-webhook.dat");

    public bool HasWebhook => OperatingSystem.IsWindows() && File.Exists(WebhookPath);

    public string? ReadWebhook()
    {
        if (!OperatingSystem.IsWindows()) return null;
        FileSafety.RejectLinks(WebhookPath);
        if (!File.Exists(WebhookPath)) return null;
        try
        {
            if (new FileInfo(WebhookPath).Length > 16 * 1024) return null;
            var data = ProtectedData.Unprotect(File.ReadAllBytes(WebhookPath), DiscordEntropy, DataProtectionScope.CurrentUser);
            try
            {
                var url = Encoding.UTF8.GetString(data);
                return CommunityUrls.IsDiscordWebhook(url) ? url : null;
            }
            finally { CryptographicOperations.ZeroMemory(data); }
        }
        catch (CryptographicException) { return null; }
    }

    public void SaveWebhook(string? url)
    {
        if (!OperatingSystem.IsWindows()) throw new UpdaterException("Discord webhook protection requires Windows.");
        FileSafety.RejectLinks(WebhookPath);
        Directory.CreateDirectory(Path.GetDirectoryName(WebhookPath)!);
        if (string.IsNullOrWhiteSpace(url))
        {
            if (File.Exists(WebhookPath)) File.Delete(WebhookPath);
            return;
        }
        if (!CommunityUrls.IsDiscordWebhook(url))
            throw new UpdaterException("Enter an HTTPS Discord webhook URL from your own server settings.");
        var bytes = Encoding.UTF8.GetBytes(url.Trim());
        var temporary = WebhookPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                file.Write(ProtectedData.Protect(bytes, DiscordEntropy, DataProtectionScope.CurrentUser));
            File.Move(temporary, WebhookPath, overwrite: true);
        }
        finally { CryptographicOperations.ZeroMemory(bytes); if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private static readonly byte[] DiscordEntropy = Encoding.UTF8.GetBytes("SevenLabs.NanoFS25Updater.DiscordWebhook");
}

public sealed class DiscordWebhookClient
{
    private readonly HttpClient _client = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        ConnectTimeout = TimeSpan.FromSeconds(10)
    })
    { Timeout = TimeSpan.FromSeconds(20) };

    public async Task<(bool Ok, string Detail)> SendAsync(string webhookUrl, string payload, CancellationToken token)
    {
        if (!CommunityUrls.IsDiscordWebhook(webhookUrl))
            return (false, "The Discord webhook URL is invalid.");
        Exception? last = null;
        for (int attempt = 0; attempt < DiscordWebhook.MaxAttempts; attempt++)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, webhookUrl)
                {
                    Content = new StringContent(payload, Encoding.UTF8, "application/json")
                };
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                using var response = await _client.SendAsync(request, token);
                if ((int)response.StatusCode is 200 or 204) return (true, "Delivered");
                if ((int)response.StatusCode is 429 or >= 500)
                {
                    last = new IOException("Discord asked the updater to retry.");
                    await Task.Delay(DiscordWebhook.RetryDelay(attempt), token);
                    continue;
                }
                return (false, $"Discord returned HTTP {(int)response.StatusCode}.");
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException)
            {
                last = ex;
                if (attempt + 1 < DiscordWebhook.MaxAttempts)
                    await Task.Delay(DiscordWebhook.RetryDelay(attempt), token);
            }
        }
        return (false, last is null ? "Discord delivery failed." : "Discord delivery failed after bounded retries.");
    }
}

public sealed class DiscordPresenceClient : IDisposable
{
    private NamedPipeClientStream? _pipe;
    private string? _applicationId;

    public string Status { get; private set; } = "Discord Rich Presence is off.";

    public static bool IsDiscordRunning()
    {
        try
        {
            return System.Diagnostics.Process.GetProcessesByName("Discord").Length > 0
                || System.Diagnostics.Process.GetProcessesByName("DiscordCanary").Length > 0
                || System.Diagnostics.Process.GetProcessesByName("DiscordPTB").Length > 0;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    public async Task<bool> PublishAsync(DiscordIntegrationSettings settings, DiscordPresenceActivity activity, CancellationToken token)
    {
        settings = DiscordIntegrationSettings.Normalize(settings);
        if (!settings.RichPresenceEnabled)
        {
            await ClearAsync(token);
            Status = "Discord Rich Presence is off.";
            return false;
        }
        if (!OperatingSystem.IsWindows())
        {
            Status = "Discord Rich Presence requires Windows and a running Discord desktop client.";
            return false;
        }
        if (!IsDiscordRunning())
        {
            Status = "Discord is not running. The updater continues without Rich Presence.";
            return false;
        }
        try
        {
            await EnsureConnectedAsync(settings.ApplicationId, token);
            var nonce = Guid.NewGuid().ToString("N");
            await WriteAsync(1, DiscordPresence.SetActivity(Environment.ProcessId, activity, nonce), token);
            Status = "Discord Rich Presence updated.";
            return true;
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException or OperationCanceledException)
        {
            DisposePipe();
            Status = "Discord Rich Presence is unavailable. The updater continues normally.";
            return false;
        }
    }

    public async Task ClearAsync(CancellationToken token)
    {
        if (_pipe is null) return;
        try
        {
            var payload = DiscordPresence.SetActivity(Environment.ProcessId, new("", ""), Guid.NewGuid().ToString("N"));
            await WriteAsync(1, payload, token);
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or OperationCanceledException) { }
        DisposePipe();
    }

    public void Dispose() => DisposePipe();

    private async Task EnsureConnectedAsync(string applicationId, CancellationToken token)
    {
        if (_pipe is { IsConnected: true } && _applicationId == applicationId) return;
        DisposePipe();
        Exception? last = null;
        for (int i = 0; i < 10; i++)
        {
            var pipe = new NamedPipeClientStream(".", "discord-ipc-" + i, PipeDirection.InOut, PipeOptions.Asynchronous);
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(TimeSpan.FromMilliseconds(250));
                await pipe.ConnectAsync(timeout.Token);
                _pipe = pipe;
                _applicationId = applicationId;
                await WriteAsync(0, DiscordPresence.Handshake(applicationId), token);
                return;
            }
            catch (Exception ex) when (ex is IOException or TimeoutException or OperationCanceledException)
            {
                last = ex;
                await pipe.DisposeAsync();
            }
        }
        throw last ?? new IOException("Discord desktop IPC was not found.");
    }

    private async Task WriteAsync(int opcode, string json, CancellationToken token)
    {
        if (_pipe is null) throw new IOException("Discord IPC is not connected.");
        var frame = DiscordPresence.Frame(opcode, json);
        await _pipe.WriteAsync(frame, token);
        await _pipe.FlushAsync(token);
    }

    private void DisposePipe()
    {
        _pipe?.Dispose();
        _pipe = null;
        _applicationId = null;
    }
}
