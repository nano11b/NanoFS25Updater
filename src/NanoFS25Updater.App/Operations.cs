using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using NanoFS25Updater.Core;
using NanoFS25Updater.Infrastructure;

namespace NanoFS25Updater.App;

public sealed partial class MainViewModel
{
    [RelayCommand] private async Task SyncAsync()
    {
        if (Busy) return;
        _syncing = true;
        _paused = false;
        _syncFailed = false;
        try
        {
            await RunAsync(async token =>
            {
                if (_offline) throw new UpdaterException("Synchronization needs a live server check. The last successful check is shown because the server could not be reached.");
                Message = "Preparing to synchronize server mods…";
                if (_settings.Server.ModsDirectory is null &&
                    (Empty(ProfilePath) ?? (_profile is { Error: null } ? _profile.SettingsFile : null)) is { } selected)
                {
                    _profile = await Task.Run(() => GameDiscovery.InspectProfile(selected, createDefault: true, validateWrite: true), token);
                }
                var sync = CreateSync();
                var progress = new Progress<TransferProgress>(UpdateTransfer);
                var result = await Task.Run(() => sync.SyncAsync(
                    _settings.Download,
                    progress,
                    token,
                    packFallback: PackFallbackMode.Confirm,
                    confirmPackFallback: async (count, bytes, _) =>
                    {
                        var size = bytes is null ? "an unknown size" : ByteFormatter.Format(bytes);
                        return await Application.Current.Dispatcher.InvokeAsync(() => Confirm(
                            $"{count} archive(s) could not be downloaded individually. Download the complete server pack ({size}) as a fallback?",
                            "Complete pack fallback"));
                    }), token);
                SetSnapshot(result.Plan.Server, true);
                await SaveManifestAsync(result.Plan.Server, token);
                SetPlan(result.Plan);
                var last = await JsonFile.ReadAsync<DateTimeOffset>(sync.Paths.LastSync, token);
                LastSync = last == default ? "Never" : last.LocalDateTime.ToString("g");
                TransferSummary = result.ServerChanged ? "Server changed. Review the new requirements."
                    : result.Installed == 0 ? "No files needed replacement" : $"{result.Installed} archives installed or updated";
                if (result.UsedPackFallback) TransferSummary += " · complete pack used";
                Message = result.ServerChanged ? "Server mods changed during synchronization. Run another pass."
                    : result.Plan.Ready ? "Synchronization complete. Ready to play."
                    : "Synchronization finished. Review remaining verification or platform DLC.";
                _log.Write("sync", Message);
                SendNotification("Synchronization finished", Message);
                Schedule();
            });
        }
        finally { _syncing = false; Indeterminate = false; SetReadiness(); await SaveHistoryAsync(); }
    }

    [RelayCommand] private void Cancel() { _paused = false; _work?.Cancel(); }
    [RelayCommand] private void Pause()
    {
        if (!_syncing) return;
        _paused = true;
        _work?.Cancel();
        // Without origin Range + strong ETag support, pause drains workers; resume restarts incomplete archives.
        Message = "Pausing downloads… Incomplete transfers restart unless the origin supports safe HTTP Range resume.";
    }
    [RelayCommand] private Task ResumeAsync() => SyncAsync();

    [RelayCommand] private async Task ClearHistoryAsync()
    {
        if (Busy) { Message = "Wait for the current operation to finish."; return; }
        foreach (var row in Transfers.Where(row => !IsActiveTransfer(row.Stage)).ToArray())
            Transfers.Remove(row);
        foreach (var key in _transfers.Where(pair => !IsActiveTransfer(pair.Value.Stage)).Select(pair => pair.Key).ToArray())
            _transfers.Remove(key);
        if (!Transfers.Any(row => IsActiveTransfer(row.Stage)))
        {
            TotalProgress = 0;
            TransferSummary = "No downloads running";
        }
        TransferRevision++;
        RefreshTransferViews();
        await SaveHistoryAsync();
    }

    private string HistoryPath => Path.Combine(_state.DirectoryPath, "transfer-history.json");
    private async Task LoadHistoryAsync()
    {
        try
        {
            foreach (var row in (await JsonFile.ReadAsync<DownloadRow[]>(HistoryPath) ?? []).TakeLast(350))
            {
                if (row?.Name is { Length: > 0 } && row.Stage is not null)
                    Transfers.Add(row);
            }
            TransferRevision++;
            RefreshTransferViews();
        }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or UpdaterException
            or NullReferenceException or ArgumentException)
        { _log.Write("download", "Transfer history could not be read."); }
    }

    private async Task SaveHistoryAsync()
    {
        try
        {
            await JsonFile.WriteAsync(HistoryPath,
                Transfers.Where(row => !IsActiveTransfer(row.Stage)).TakeLast(350).ToArray());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UpdaterException)
        { _log.Write("download", "Transfer history could not be saved."); }
    }

    public string TransferFor(string name)
    {
        var row = Transfers.FirstOrDefault(item =>
            item?.Name is { } existing && existing.Equals(name, StringComparison.OrdinalIgnoreCase));
        return row is null ? "—" : row.Stage == "Downloading" ? $"{row.Progress:0}%" : row.Stage ?? "—";
    }

    private void SetStoppedTransfers(string stage)
    {
        foreach (var row in Transfers.Where(row => row.Stage is "Downloading" or "Queued" or "Installing").ToArray())
        {
            Transfers[Transfers.IndexOf(row)] = row with { Stage = stage };
            if (_transfers.TryGetValue(row.Name, out var item)) _transfers[row.Name] = item with { Stage = stage };
        }
        TransferRevision++;
        RefreshTransferViews();
    }

    private void UpdateTransfer(TransferProgress progress)
    {
        _transfers[progress.Name] = progress;
        var index = Transfers.IndexOf(Transfers.FirstOrDefault(row => row.Name == progress.Name)!);
        var amount = progress.Bytes == 0 ? "—" : $"{Bytes(progress.Bytes)} / {Bytes(progress.Total)}";
        var speed = progress.Speed <= 0 ? "—" : Bytes((long)progress.Speed) + "/s";
        var eta = FormatEta(progress.Remaining);
        double percent = progress.Total > 0 ? 100.0 * progress.Bytes / progress.Total.Value : progress.Stage is "Installed" or "Downloaded" ? 100 : 0;
        var row = new DownloadRow(progress.Name, progress.Stage, amount, speed, eta, percent);
        if (index < 0) Transfers.Add(row);
        else Transfers[index] = row;
        var active = _transfers.Values.Where(item => item.Stage == "Downloading").ToArray();
        long total = active.Sum(item => item.Total ?? 0);
        TotalProgress = total > 0 ? 100.0 * active.Where(item => item.Total is not null).Sum(item => item.Bytes) / total
            : progress.Count > 0 ? 100.0 * progress.Finished / progress.Count : percent;
        Indeterminate = active.Any(item => item.Total is null);
        TransferRevision++;
        var aggregateSpeed = active.Sum(item => item.Speed);
        var remainingBytes = active.Where(item => item.Total is not null).Sum(item => Math.Max(0, item.Total!.Value - item.Bytes));
        var aggregateEta = aggregateSpeed > 0 && remainingBytes > 0
            ? FormatEta(TimeSpan.FromSeconds(Math.Min(remainingBytes / aggregateSpeed, TimeSpan.MaxValue.TotalSeconds / 2)))
            : null;
        TransferSummary = active.Length > 0
            ? $"{active.Length} downloading · {Bytes((long)aggregateSpeed)}/s"
                + (aggregateEta is null ? "" : $" · ETA {aggregateEta}")
            : $"{progress.Stage} · {progress.Name}";
        RefreshTransferViews();
        SetReadiness();
    }

    private static string FormatEta(TimeSpan? remaining)
    {
        if (remaining is not { } eta || eta < TimeSpan.Zero) return "—";
        if (eta.TotalHours >= 24) return $"{(int)eta.TotalHours}:{eta.Minutes:00}:{eta.Seconds:00}";
        return eta.ToString(@"hh\:mm\:ss");
    }

    [RelayCommand] private Task ArchiveRowAsync(ModComparison? row)
    {
        SelectedMod = row;
        return ArchiveAsync(null);
    }

    [RelayCommand] private async Task ArchiveAsync(string? mode)
    {
        var rows = mode switch
        {
            "Retired" => _plan?.Mods.Where(m => m.Status == ModStatus.NoLongerRequired).ToArray() ?? [],
            "Exact" when _plan?.Server.ManifestAvailable == true => _plan.Mods.Where(m => m.Remote is null && m.Local is not null).ToArray(),
            _ when SelectedMod is { Remote: null, Local: not null } selected => [selected],
            _ => []
        };
        if (rows.Length == 0) { Message = "Select an unrelated or retired archive first."; return; }
        if (!Confirm($"Move {rows.Length} ZIP file(s) out of the active mods folder into recoverable backups?", "Archive mods")) return;
        await RunAsync(async token =>
        {
            var sync = CreateSync();
            var verified = await Task.Run(() => sync.CheckAsync(token), token);
            if (!verified.Server.ManifestAvailable || rows.Any(row => verified.Mods.All(m =>
                !m.FileName.Equals(row.FileName, StringComparison.OrdinalIgnoreCase) || m.Remote is not null)))
                throw new UpdaterException("Mod requirements changed. Review the new active list before archiving.");
            foreach (var row in rows) await sync.ArchiveAsync(row.FileName, token);
            SetPlan(await Task.Run(() => sync.CheckAsync(token), token));
            Message = $"Archived {rows.Length} ZIP file(s).";
        });
    }

    [RelayCommand] private Task LoadBackupsAsync() => RunAsync(async token =>
    {
        Backups.Clear();
        SelectedBackup = null;
        if (_profile is not { Error: null, ModsDirectory: not null })
        {
            _backupsFolder = null;
            RefreshBackupViews();
            return;
        }
        var sync = CreateSync();
        _backupsFolder = sync.Paths.Backups;
        if (_settings.BackupRetentionDays > 0)
        {
            var pruned = await sync.PruneBackupsAsync(_settings.BackupRetentionDays, token);
            if (pruned > 0) _log.Write("archive", $"Pruned {pruned} backup(s) under the retention policy.");
        }
        foreach (var item in await sync.BackupsAsync(token))
        {
            long? size = null;
            try
            {
                var zip = Path.Combine(sync.Paths.Backups, item.Id + ".zip");
                if (File.Exists(zip)) size = new FileInfo(zip).Length;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            var integrity = await sync.VerifyBackupAsync(item, token);
            Backups.Add(item with { Size = size, Integrity = integrity });
        }
        RefreshBackupViews();
    });

    [RelayCommand] private Task VerifySelectedBackupAsync() => RunAsync(async token =>
    {
        if (SelectedBackup is not { } backup) { Message = "Select a backup to verify."; return; }
        var sync = CreateSync();
        var integrity = await sync.VerifyBackupAsync(backup, token);
        var index = Backups.IndexOf(backup);
        if (index >= 0) Backups[index] = backup with { Integrity = integrity };
        SelectedBackup = Backups.ElementAtOrDefault(index) ?? backup with { Integrity = integrity };
        RefreshBackupViews();
        Message = $"{backup.FileName}: {integrity}.";
    });

    [RelayCommand] private async Task RestoreAsync()
    {
        if (SelectedBackup is not { } backup) { Message = "Select a backup to restore."; return; }
        if (!Confirm($"Restore {backup.FileName}? The current file will be backed up if it exists.", "Restore backup")) return;
        await RunAsync(async token =>
        {
            var sync = CreateSync();
            await sync.RestoreAsync(backup, token);
            Backups.Clear();
            SelectedBackup = null;
            _backupsFolder = sync.Paths.Backups;
            foreach (var item in await sync.BackupsAsync(token))
            {
                long? size = null;
                try
                {
                    var zip = Path.Combine(sync.Paths.Backups, item.Id + ".zip");
                    if (File.Exists(zip)) size = new FileInfo(zip).Length;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                Backups.Add(item with { Size = size });
            }
            RefreshBackupViews();
            _plan = null;
            Message = $"Restored {backup.FileName}. Check for updates to refresh compatibility.";
        });
    }

    [RelayCommand] private async Task LaunchAsync()
    {
        if (Busy) { Message = "Wait for the current operation before launching."; return; }
        if (_game is null) { Navigate("Settings"); Message = "Select your Farming Simulator 25 installation first."; return; }
        if ((_plan?.Ready != true || _plan.Server.Fingerprint != _snapshot?.Fingerprint || Connection != "Feed responding"
            || DateTimeOffset.UtcNow - _plan.Server.CheckedAt > TimeSpan.FromMinutes(15))
            && !Confirm("Readiness is incomplete. Launch Farming Simulator 25 and join anyway?", "Join Server")) return;
        await RunAsync(_ =>
        {
            if (_profile is { Error: null, ModsDirectory: not null })
                CreateSync().WithModsLock(() => GameDiscovery.Launch(_game, _profile));
            else GameDiscovery.Launch(_game, _profile);
            try { Clipboard.SetText(ServerName); }
            catch (Exception ex) when (ex is ExternalException or InvalidOperationException) { }
            Message = $"Game launched. Server name copied — in Multiplayer → Join Game, paste or search for {ServerName}.";
            return Task.CompletedTask;
        });
    }

    [RelayCommand] private async Task ExportAsync()
    {
        var dialog = new SaveFileDialog
        {
            Title = "Export support diagnostics", Filter = "ZIP archive (*.zip)|*.zip",
            FileName = $"NanoFS25Updater-diagnostics-{DateTime.Now:yyyyMMdd-HHmmss}.zip", AddExtension = true, OverwritePrompt = false
        };
        if (dialog.ShowDialog() != true) return;
        await RunAsync(async token =>
        {
            await Task.Run(() => _log.Export(dialog.FileName, _profile, HasFeedAccess(), Connection), token);
            Message = "Support archive exported.";
        });
    }

    [RelayCommand] private void RefreshActivity()
    {
        try
        {
            Activity.Clear();
            foreach (var note in _log.Read())
                Activity.Add(note with { Time = note.Time.ToLocalTime() });
            RefreshActivityViews();
            if (_log.WriteFailure is { } failure) Message = failure;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UpdaterException)
        { Message = "The recent activity log could not be read."; }
    }

    [RelayCommand] private void CopyActivity()
    {
        var rows = FilteredActivity.Cast<ActivityLog.Event>().ToArray();
        if (rows.Length == 0) { Message = "No activity entries to copy."; return; }
        try
        {
            Clipboard.SetText(string.Join(Environment.NewLine,
                rows.Select(row => $"{row.Time:g}\t{row.Category}\t{row.Message}")));
            Message = $"Copied {rows.Length} activity entries.";
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.ExternalException or InvalidOperationException)
        { Message = "The clipboard was unavailable."; }
    }

    [RelayCommand] private Task CheckAppUpdateAsync() => CheckApplicationUpdateAsync(true);

    private Task CheckApplicationUpdateAsync(bool manual) => RunAsync(async token =>
    {
        try
        {
            var release = await _updates.CheckAsync(_settings.Release, token);
            AppUpdateStatus = release is null ? "This version is current on the selected channel." : $"Version {release.Version} is available.";
            SetReadiness();
            _log.Write("app-update", AppUpdateStatus);
            if (release is null) return;
            if (!manual) { SendNotification("Application update available", AppUpdateStatus); return; }
            if (!Confirm($"Install Nano's FS25 Updater {release.Version}?\n\n{release.Notes}", "Seven Labs application update")) return;
            var file = await _updates.DownloadAsync(_settings.Release, release, new Progress<TransferProgress>(UpdateTransfer), token);
            if (!Confirm("The installer passed verification. Open it and close this updater?", "Install verified application update")) return;
            if (!release.Sha256.Equals(await ModInventory.Sha256Async(file, token), StringComparison.OrdinalIgnoreCase))
                throw new UpdaterException("The application installer changed after verification.");
            Process.Start(new ProcessStartInfo(file) { UseShellExecute = true });
            ExitRequested?.Invoke();
        }
        catch (Exception ex) when (ex is IOException or UpdaterException)
        {
            AppUpdateStatus = ex.Message;
            SetReadiness();
            Message = AppUpdateStatus;
            _log.Write("app-update", AppUpdateStatus);
        }
    });

    private string MapCache => Path.Combine(_state.DirectoryPath, "maps",
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(_settings.Server.BaseUrl.AbsoluteUri)))[..16] + ".jpg");

    private async Task LoadCachedMapAsync(CancellationToken token)
    {
        var cache = MapCache;
        try
        {
            FileSafety.RejectLinks(cache);
            if (!File.Exists(cache) || new FileInfo(cache).Length > 4 * 1024 * 1024) return;
            MapImage = Decode(await File.ReadAllBytesAsync(cache, token));
            MapStatus = $"Cached · {File.GetLastWriteTime(cache):g}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UpdaterException or NotSupportedException
            or ArgumentException or NullReferenceException or InvalidOperationException
            or System.Runtime.InteropServices.COMException) { MapStatus = "Cached preview unavailable"; }
    }

    private async Task RefreshMapAsync(IServerProvider server, CancellationToken token)
    {
        if (DateTimeOffset.UtcNow < _nextMap) return;
        _nextMap = DateTimeOffset.UtcNow.AddSeconds(_settings.Server.MapSeconds);
        try
        {
            var cache = MapCache;
            FileSafety.RejectLinks(cache);
            var bytes = await server.GetMapAsync(token);
            MapImage = Decode(bytes);
            MapStatus = $"Live preview · {DateTime.Now:t}";
            Directory.CreateDirectory(Path.GetDirectoryName(cache)!);
            var temp = cache + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                await using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    await output.WriteAsync(bytes, token);
                File.Move(temp, cache, overwrite: true);
            }
            finally { File.Delete(temp); }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UpdaterException or NotSupportedException
            or ArgumentException or System.Runtime.InteropServices.COMException)
        {
            MapStatus = MapImage is null ? "Preview unavailable" : "Cached preview · refresh unavailable";
            _log.Write("map", "The map preview could not be refreshed.");
        }
    }

    private static BitmapImage Decode(byte[] bytes)
    {
        if (bytes.Length < 4 || bytes[0] != 0xff || bytes[1] != 0xd8) throw new UpdaterException("The map feed did not return JPEG data.");
        using var stream = new MemoryStream(bytes);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.DecodePixelWidth = 600;
        image.StreamSource = stream;
        image.EndInit();
        if (image.PixelHeight > 1200) throw new UpdaterException("The map preview exceeds supported dimensions.");
        image.Freeze();
        return image;
    }
}
