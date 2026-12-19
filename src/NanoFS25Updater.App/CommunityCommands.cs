using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using NanoFS25Updater.Core;
using NanoFS25Updater.Infrastructure;

namespace NanoFS25Updater.App;

public sealed partial class MainViewModel
{
    public ObservableCollection<CommunityProfile> Communities { get; } = [];
    public ObservableCollection<CommunityAnnouncement> Announcements { get; } = [];
    public ObservableCollection<CommunityEventRow> EventRows { get; } = [];
    public ObservableCollection<DirectoryEntry> DirectoryEntries { get; } = [];
    public ObservableCollection<DiscordDeliveryRecord> DiscordDeliveries { get; } = [];
    public string[] AnnouncementCategories { get; } =
        ["All", "General", "Mod updates", "Server maintenance", "Community events", "Important notices", "Application releases"];
    public string[] EventCategoryNames { get; } = CommunityEvents.Categories;

    [ObservableProperty] private string communitySearch = "";
    [ObservableProperty] private string selectedCommunityId = "impulse101";
    [ObservableProperty] private string communityName = "Impulse 101";
    [ObservableProperty] private string communityDescription = "";
    [ObservableProperty] private string communityWebsite = "https://impulse101.cc/";
    [ObservableProperty] private string communityDiscordInvite = "";
    [ObservableProperty] private string communityRules = "";
    [ObservableProperty] private string communityContact = "";
    [ObservableProperty] private string communityAnnouncementFeed = "";
    [ObservableProperty] private string communityEventFeed = "";
    [ObservableProperty] private string communityAccent = "";
    [ObservableProperty] private bool communityFavorite;
    [ObservableProperty] private string communityStatus = "Community features are optional.";
    [ObservableProperty] private string communityServerSummary = "";
    [ObservableProperty] private string impulseStatusSummary = "Check the selected Impulse 101 server to refresh availability, map, and required mods.";
    [ObservableProperty] private string announcementFilter = "All";
    [ObservableProperty] private string announcementStatus = "No announcement feed has been retrieved.";
    [ObservableProperty] private int unreadAnnouncementCount;
    [ObservableProperty] private bool announcementsEmpty = true;
    [ObservableProperty] private string eventStatus = "No community events are scheduled.";
    [ObservableProperty] private bool eventsEmpty = true;
    [ObservableProperty] private string eventName = "";
    [ObservableProperty] private string eventDescription = "";
    [ObservableProperty] private string eventDate = DateTime.Now.ToString("yyyy-MM-dd");
    [ObservableProperty] private string eventTime = "19:00";
    [ObservableProperty] private string eventTimeZone = TimeZoneInfo.Local.Id;
    [ObservableProperty] private string eventCategory = "Multiplayer sessions";
    [ObservableProperty] private string eventUrl = "";
    [ObservableProperty] private bool eventReminderEnabled = true;
    [ObservableProperty] private string directorySearch = "";
    [ObservableProperty] private string directoryStatus = "Local servers only. No hosted Seven Labs directory is configured.";
    [ObservableProperty] private string sharePreview = "Import a .nanofs25server or .nanofs25community file to preview it before applying.";
    [ObservableProperty] private string multiplayerPrepSummary = "Select a server and check availability to prepare multiplayer.";
    [ObservableProperty] private string modChangeExport = "Check the server to generate a sanitized change summary.";
    [ObservableProperty] private bool discordRichPresenceEnabled;
    [ObservableProperty] private bool discordShareServer;
    [ObservableProperty] private bool discordShareSync = true;
    [ObservableProperty] private bool discordShareCommunity;
    [ObservableProperty] private bool discordShareMap;
    [ObservableProperty] private string discordApplicationId = "";
    [ObservableProperty] private bool discordWebhookEnabled;
    [ObservableProperty] private string discordWebhookStatus = "No Discord webhook is stored.";
    [ObservableProperty] private string discordPresenceStatus = "Discord Rich Presence is off.";
    [ObservableProperty] private bool discordNotifyManifest = true;
    [ObservableProperty] private bool discordNotifyMods = true;
    [ObservableProperty] private bool discordNotifyAvailability;
    [ObservableProperty] private bool discordNotifySyncCompleted = true;
    [ObservableProperty] private bool discordNotifySyncFailed = true;
    [ObservableProperty] private bool discordNotifyAnnouncements;
    [ObservableProperty] private bool discordNotifyUpdates;
    [ObservableProperty] private bool discordNotifyMaintenance;
    [ObservableProperty] private string privacySummary = "External integrations are optional and disabled until you enable them.";

    private CommunityStore CommunityStore => new(_state.DirectoryPath);
    private AnnouncementStore AnnouncementStore => new(_state.DirectoryPath);
    private CommunityEventStore EventStore => new(_state.DirectoryPath);
    private DiscordCredentialStore DiscordCredentials => new(_state);
    private DiscordWebhookClient DiscordWebhooks { get; } = new();
    private DiscordPresenceClient DiscordPresenceClient { get; } = new();
    private readonly List<DateTimeOffset> _discordSends = [];
    private readonly HashSet<string> _discordDedupe = new(StringComparer.OrdinalIgnoreCase);
    private SharedImportPreview? _pendingShare;
    private string? _enteredWebhook;
    private DateTimeOffset _nextPresence;

    public string? EnteredWebhook { private get => _enteredWebhook; set => _enteredWebhook = value; }

    private async Task LoadCommunityAsync()
    {
        try
        {
            var document = await CommunityStore.LoadAsync();
            if (!string.IsNullOrWhiteSpace(_settings.ActiveCommunityId))
                document = document with { ActiveCommunityId = _settings.ActiveCommunityId };
            ApplyCommunityDocument(document);
            LoadDiscordSettings();
            await RefreshAnnouncementsAsync(false);
            await RefreshEventsAsync();
            RefreshDirectory();
            RefreshMultiplayerPrep();
            _log.Write("startup", "Community profiles loaded.");
        }
        catch (Exception error)
        {
            CommunityStatus = "Community data could not be loaded. Core synchronization is unaffected.";
            _log.Write("warning", "Community startup: " + (error.GetBaseException().Message ?? "unknown"));
        }
    }

    private void ApplyCommunityDocument(CommunityDocument document)
    {
        Communities.Clear();
        foreach (var community in CommunityProfiles.Search(document.Communities, CommunitySearch))
            Communities.Add(community);
        SelectedCommunityId = document.ActiveCommunityId;
        var selected = document.Communities.FirstOrDefault(c => c.Id.Equals(SelectedCommunityId, StringComparison.OrdinalIgnoreCase))
            ?? document.Communities[0];
        BindCommunity(selected);
        RefreshCommunityServerSummary(document.Communities);
    }

    private void BindCommunity(CommunityProfile community)
    {
        CommunityName = community.Name;
        CommunityDescription = community.Description;
        CommunityWebsite = community.Website;
        CommunityDiscordInvite = community.DiscordInvite;
        CommunityRules = community.Rules;
        CommunityContact = community.Contact;
        CommunityAnnouncementFeed = community.AnnouncementFeedUrl;
        CommunityEventFeed = community.EventFeedUrl;
        CommunityAccent = community.AccentColor;
        CommunityFavorite = community.Favorite;
        CommunityStatus = community.Featured
            ? $"{community.Name} is the featured community. Links open only when you choose them."
            : $"{community.Name} is a local community profile.";
        ImpulseStatusSummary = BuildImpulseSummary(community);
        RefreshMultiplayerPrep();
    }

    private void RefreshCommunityServerSummary(IEnumerable<CommunityProfile> communities)
    {
        var selected = communities.FirstOrDefault(c => c.Id.Equals(SelectedCommunityId, StringComparison.OrdinalIgnoreCase));
        var ids = selected?.ServerIds ?? [];
        var names = (_settings.Profiles ?? [_settings.Server])
            .Where(p => ids.Contains(p.Id, StringComparer.OrdinalIgnoreCase))
            .Select(p => p.DisplayName);
        CommunityServerSummary = names.Any()
            ? "Associated servers: " + string.Join(", ", names)
            : "No local server profiles are associated with this community.";
    }

    private string BuildImpulseSummary(CommunityProfile community)
    {
        if (!community.Id.Equals("impulse101", StringComparison.OrdinalIgnoreCase)
            && !community.ServerIds.Contains("impulse101", StringComparer.OrdinalIgnoreCase))
            return "This community does not use the Impulse 101 public status feed.";
        if (_snapshot is null)
            return "Impulse 101 status has not been checked yet. Unavailable community services do not block mod synchronization.";
        return $"{_snapshot.Name} · {_snapshot.Map ?? "Unknown map"} · {_snapshot.Mods.Count} required entries · {_snapshot.Players?.ToString() ?? "?"} players · checked {_snapshot.CheckedAt.LocalDateTime:g}";
    }

    [RelayCommand]
    private async Task SaveCommunityAsync()
    {
        try
        {
            var document = await CommunityStore.LoadAsync();
            var current = document.Communities.FirstOrDefault(c => c.Id.Equals(SelectedCommunityId, StringComparison.OrdinalIgnoreCase))
                ?? new CommunityProfile { Id = SelectedCommunityId };
            var updated = CommunityProfiles.Normalize(current with
            {
                Name = CommunityName,
                Description = CommunityDescription,
                Website = CommunityWebsite,
                DiscordInvite = CommunityDiscordInvite,
                Rules = CommunityRules,
                Contact = CommunityContact,
                AnnouncementFeedUrl = CommunityAnnouncementFeed,
                EventFeedUrl = CommunityEventFeed,
                AccentColor = CommunityAccent,
                Favorite = CommunityFavorite,
                ServerIds = current.ServerIds.Count > 0 ? current.ServerIds : [_settings.Server.Id]
            }, featuredDefault: current.Id.Equals("impulse101", StringComparison.OrdinalIgnoreCase));
            var rows = document.Communities.Where(c => !c.Id.Equals(updated.Id, StringComparison.OrdinalIgnoreCase)).Append(updated).ToList();
            await CommunityStore.SaveAsync(new(rows, updated.Id));
            _settings = AppState.Normalize(_settings with { ActiveCommunityId = updated.Id });
            await _state.SaveAsync(_settings);
            ApplyCommunityDocument(await CommunityStore.LoadAsync());
            CommunityStatus = $"Saved {updated.Name}.";
            _log.Write("community", $"Saved community profile {updated.Id}.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or UpdaterException)
        {
            CommunityStatus = error is UpdaterException update ? update.Message : "The community profile could not be saved.";
        }
    }

    [RelayCommand]
    private async Task AddCommunityAsync()
    {
        var document = await CommunityStore.LoadAsync();
        var created = CommunityProfiles.Normalize(new CommunityProfile
        {
            Id = "community-" + Guid.NewGuid().ToString("N")[..8],
            Name = "New community",
            ServerIds = [_settings.Server.Id]
        });
        await CommunityStore.SaveAsync(new(document.Communities.Append(created).ToList(), created.Id));
        ApplyCommunityDocument(await CommunityStore.LoadAsync());
        CommunityStatus = "Added a local community profile. Edit the details and save.";
    }

    [RelayCommand]
    private async Task RemoveCommunityAsync()
    {
        if (SelectedCommunityId.Equals("impulse101", StringComparison.OrdinalIgnoreCase))
        {
            CommunityStatus = "The featured Impulse 101 community stays available. You can ignore it without removing it.";
            return;
        }
        if (!Confirm($"Remove community “{CommunityName}”? Server profiles and mods are not changed.", "Remove community"))
            return;
        var document = await CommunityStore.LoadAsync();
        var rows = document.Communities.Where(c => !c.Id.Equals(SelectedCommunityId, StringComparison.OrdinalIgnoreCase)).ToList();
        await CommunityStore.SaveAsync(new(rows, "impulse101"));
        ApplyCommunityDocument(await CommunityStore.LoadAsync());
        CommunityStatus = "Community removed. Local mods were not changed.";
    }

    [RelayCommand]
    private async Task SelectCommunityAsync(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return;
        var document = await CommunityStore.LoadAsync();
        var selected = document.Communities.FirstOrDefault(c => c.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (selected is null) return;
        await CommunityStore.SaveAsync(document with { ActiveCommunityId = selected.Id });
        _settings = AppState.Normalize(_settings with { ActiveCommunityId = selected.Id });
        await _state.SaveAsync(_settings);
        ApplyCommunityDocument(await CommunityStore.LoadAsync());
        await RefreshAnnouncementsAsync(false);
        await RefreshEventsAsync();
        RefreshDirectory();
    }

    [RelayCommand]
    private async Task SearchCommunitiesAsync()
    {
        ApplyCommunityDocument(await CommunityStore.LoadAsync());
    }

    [RelayCommand]
    private async Task ImportCommunityLogoAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choose a community logo",
            Filter = "Images|*.png;*.jpg;*.jpeg;*.gif;*.webp",
            CheckFileExists = true
        };
        if (dialog.ShowDialog() != true) return;
        try
        {
            var bytes = await File.ReadAllBytesAsync(dialog.FileName);
            var name = new CommunityAssetStore(_state.DirectoryPath).Save(SelectedCommunityId, bytes, banner: false);
            var document = await CommunityStore.LoadAsync();
            var rows = document.Communities.Select(c => c.Id.Equals(SelectedCommunityId, StringComparison.OrdinalIgnoreCase)
                ? c with { LogoFileName = name } : c).ToList();
            await CommunityStore.SaveAsync(document with { Communities = rows });
            CommunityStatus = "Saved a validated community logo. Seven Labs branding is unchanged.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or UpdaterException)
        {
            CommunityStatus = error is UpdaterException update ? update.Message : "The community logo could not be saved.";
        }
    }

    [RelayCommand]
    private void OpenCommunityWebsite() => OpenUrl(CommunityWebsite);

    [RelayCommand]
    private void OpenCommunityDiscord()
    {
        if (!CommunityUrls.IsDiscordInvite(CommunityDiscordInvite))
        {
            CommunityStatus = "No validated Discord invitation is configured for this community.";
            return;
        }
        OpenUrl(CommunityDiscordInvite);
    }

    [RelayCommand]
    private async Task RefreshAnnouncementsAsync() => await RefreshAnnouncementsAsync(true);

    private async Task RefreshAnnouncementsAsync(bool fetchRemote)
    {
        try
        {
            var community = (await CommunityStore.LoadAsync()).Communities
                .FirstOrDefault(c => c.Id.Equals(SelectedCommunityId, StringComparison.OrdinalIgnoreCase));
            AnnouncementCacheDocument? cache = community is null ? null : await AnnouncementStore.ReadAsync(community.Id);
            if (fetchRemote && community is not null && CommunityUrls.TryHttpUrl(community.AnnouncementFeedUrl, out _))
            {
                try
                {
                    var fetched = await new HttpAnnouncementProvider(new CommunityHttp(CommunityHttpClient)).FetchAsync(community, CancellationToken.None);
                    cache = new(community.Id, DateTimeOffset.UtcNow, community.AnnouncementFeedUrl, MergeAnnouncementState(fetched, cache?.Items));
                    await AnnouncementStore.WriteAsync(cache);
                }
                catch (Exception error) when (error is IOException or UpdaterException or System.Text.Json.JsonException)
                {
                    AnnouncementStatus = cache is null
                        ? "The announcement feed is unavailable. No announcements were invented."
                        : $"The announcement feed is unavailable. Showing cached items from {cache.FetchedAt.LocalDateTime:g}.";
                }
            }
            var items = AnnouncementFeed.Visible(cache?.Items ?? [], DateTimeOffset.UtcNow, SelectedCommunityId, AnnouncementFilter);
            Announcements.Clear();
            foreach (var item in items) Announcements.Add(item);
            UnreadAnnouncementCount = items.Count(i => i.Unread);
            AnnouncementsEmpty = Announcements.Count == 0;
            if (cache is null)
                AnnouncementStatus = community?.AnnouncementFeedUrl is { Length: > 0 }
                    ? "No cached announcements are available."
                    : "No authorized announcement feed is configured for this community.";
            else if (fetchRemote == false || AnnouncementStatus.StartsWith("The announcement", StringComparison.Ordinal) == false)
                AnnouncementStatus = $"{items.Count} announcement(s) · cached {cache.FetchedAt.LocalDateTime:g} · source {community?.Name}";
        }
        catch (Exception error)
        {
            AnnouncementStatus = "Announcements could not be refreshed.";
            _log.Write("warning", "Announcements: " + (error.GetBaseException().Message ?? "unknown"));
        }
    }

    private ServerHttp CommunityHttpClient { get; } = new(ServerHttp.Create());

    private static IReadOnlyList<CommunityAnnouncement> MergeAnnouncementState(
        IReadOnlyList<CommunityAnnouncement> fetched,
        IReadOnlyList<CommunityAnnouncement>? previous)
    {
        var prior = (previous ?? []).ToDictionary(a => a.Id, StringComparer.OrdinalIgnoreCase);
        return fetched.Select(item => prior.TryGetValue(item.Id, out var old)
            ? item with { Unread = old.Unread, Dismissed = old.Dismissed, Pinned = item.Pinned || old.Pinned }
            : item).ToList();
    }

    [RelayCommand]
    private async Task MarkAnnouncementsReadAsync()
    {
        var cache = await AnnouncementStore.ReadAsync(SelectedCommunityId);
        if (cache is null) return;
        await AnnouncementStore.WriteAsync(cache with { Items = cache.Items.Select(i => i with { Unread = false }).ToList() });
        await RefreshAnnouncementsAsync(false);
    }

    [RelayCommand]
    private async Task DismissAnnouncementAsync(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return;
        var cache = await AnnouncementStore.ReadAsync(SelectedCommunityId);
        if (cache is null) return;
        await AnnouncementStore.WriteAsync(cache with
        {
            Items = cache.Items.Select(i => i.Id.Equals(id, StringComparison.OrdinalIgnoreCase) ? i with { Dismissed = true, Unread = false } : i).ToList()
        });
        await RefreshAnnouncementsAsync(false);
    }

    [RelayCommand]
    private async Task PinAnnouncementAsync(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return;
        var cache = await AnnouncementStore.ReadAsync(SelectedCommunityId);
        if (cache is null) return;
        await AnnouncementStore.WriteAsync(cache with
        {
            Items = cache.Items.Select(i => i.Id.Equals(id, StringComparison.OrdinalIgnoreCase) ? i with { Pinned = !i.Pinned } : i).ToList()
        });
        await RefreshAnnouncementsAsync(false);
    }

    private async Task RefreshEventsAsync()
    {
        var local = await EventStore.LoadAsync();
        var community = (await CommunityStore.LoadAsync()).Communities
            .FirstOrDefault(c => c.Id.Equals(SelectedCommunityId, StringComparison.OrdinalIgnoreCase));
        var remote = Array.Empty<CommunityEvent>();
        if (community is not null && CommunityUrls.TryHttpUrl(community.EventFeedUrl, out _))
        {
            try { remote = (await new HttpEventProvider(new CommunityHttp(CommunityHttpClient)).FetchAsync(community, CancellationToken.None)).ToArray(); }
            catch (Exception error) when (error is IOException or UpdaterException or System.Text.Json.JsonException)
            {
                EventStatus = "The event feed is unavailable. Local events remain visible.";
            }
        }
        var upcoming = CommunityEvents.Upcoming(local.Concat(remote), DateTimeOffset.UtcNow, SelectedCommunityId);
        EventRows.Clear();
        foreach (var item in upcoming) EventRows.Add(CommunityEventRow.From(item));
        EventsEmpty = EventRows.Count == 0;
        if (!EventStatus.Contains("unavailable", StringComparison.OrdinalIgnoreCase))
            EventStatus = EventsEmpty ? "No upcoming events for this community." : $"{EventRows.Count} upcoming event(s). Times use each event time zone.";
        foreach (var due in CommunityEvents.DueReminders(upcoming, DateTimeOffset.UtcNow))
            SendNotification("Community event reminder", $"{due.Name} starts {CommunityEvents.Display(due)}.");
    }

    [RelayCommand]
    private async Task AddEventAsync()
    {
        if (!DateTime.TryParse(EventDate + " " + EventTime, out var local))
        {
            EventStatus = "Enter the event date as yyyy-MM-dd and the time as HH:mm.";
            return;
        }
        var created = CommunityEvents.Normalize(new CommunityEvent
        {
            CommunityId = SelectedCommunityId,
            Name = EventName,
            Description = EventDescription,
            StartsAt = CommunityEvents.ToUtc(local, EventTimeZone),
            TimeZoneId = EventTimeZone,
            ServerId = _settings.Server.Id,
            Url = EventUrl,
            Category = EventCategory,
            ReminderEnabled = EventReminderEnabled
        });
        if (created.Name.Length == 0)
        {
            EventStatus = "Enter an event name.";
            return;
        }
        var rows = (await EventStore.LoadAsync()).Append(created).ToList();
        await EventStore.SaveAsync(rows);
        EventName = "";
        EventDescription = "";
        await RefreshEventsAsync();
        EventStatus = "Saved a local event. Attendance is not published.";
    }

    [RelayCommand]
    private async Task RemoveEventAsync(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return;
        var rows = (await EventStore.LoadAsync()).Where(e => !e.Id.Equals(id, StringComparison.OrdinalIgnoreCase)).ToList();
        await EventStore.SaveAsync(rows);
        await RefreshEventsAsync();
    }

    private void RefreshDirectory()
    {
        var rows = CommunityDirectory.Search(
            CommunityDirectory.Build(_settings.Profiles ?? [_settings.Server], Communities),
            DirectorySearch);
        DirectoryEntries.Clear();
        foreach (var row in rows) DirectoryEntries.Add(row);
        DirectoryStatus = $"{DirectoryEntries.Count} local listing(s). User-configured, featured, and listed servers stay distinct. No hosted directory is configured.";
    }

    [RelayCommand] private void SearchDirectory() => RefreshDirectory();

    [RelayCommand]
    private async Task ExportSharedServerAsync()
    {
        var community = (await CommunityStore.LoadAsync()).Communities
            .FirstOrDefault(c => c.Id.Equals(SelectedCommunityId, StringComparison.OrdinalIgnoreCase));
        var dialog = new SaveFileDialog
        {
            Title = "Export shareable server profile",
            Filter = "NanoFS25 server (*.nanofs25server)|*.nanofs25server",
            FileName = $"nanofs25-{_settings.Server.Id}.nanofs25server",
            AddExtension = true
        };
        if (dialog.ShowDialog() != true) return;
        await File.WriteAllTextAsync(dialog.FileName, SharedProfiles.ExportServer(_settings.Server, community));
        SharePreview = "Exported a non-secret server package. Feed codes and webhook URLs were omitted.";
        Message = SharePreview;
    }

    [RelayCommand]
    private async Task ExportSharedCommunityAsync()
    {
        var document = await CommunityStore.LoadAsync();
        var community = document.Communities.First(c => c.Id.Equals(SelectedCommunityId, StringComparison.OrdinalIgnoreCase));
        var servers = (_settings.Profiles ?? [_settings.Server]).Where(p => community.ServerIds.Contains(p.Id, StringComparer.OrdinalIgnoreCase));
        var dialog = new SaveFileDialog
        {
            Title = "Export shareable community profile",
            Filter = "NanoFS25 community (*.nanofs25community)|*.nanofs25community",
            FileName = $"nanofs25-{community.Id}.nanofs25community",
            AddExtension = true
        };
        if (dialog.ShowDialog() != true) return;
        await File.WriteAllTextAsync(dialog.FileName, SharedProfiles.ExportCommunity(community, servers));
        SharePreview = "Exported a non-secret community package.";
        Message = SharePreview;
    }

    [RelayCommand]
    private async Task PreviewSharedProfileAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Preview shared profile",
            Filter = "NanoFS25 packages|*.nanofs25server;*.nanofs25community;*.json",
            CheckFileExists = true
        };
        if (dialog.ShowDialog() != true) return;
        try
        {
            var json = await File.ReadAllTextAsync(dialog.FileName);
            var communities = (await CommunityStore.LoadAsync()).Communities;
            _pendingShare = SharedProfiles.Preview(json, _settings.Profiles ?? [_settings.Server], communities);
            SharePreview = string.Join(Environment.NewLine, _pendingShare.Lines.Concat(_pendingShare.Warnings));
        }
        catch (Exception error) when (error is IOException or UpdaterException or System.Text.Json.JsonException)
        {
            _pendingShare = null;
            SharePreview = error is UpdaterException update ? update.Message : "The shared profile could not be previewed.";
        }
    }

    [RelayCommand]
    private async Task ApplySharedProfileAsync()
    {
        if (_pendingShare is null)
        {
            SharePreview = "Preview a shared profile before importing it.";
            return;
        }
        if (!Confirm("Import the previewed profiles? This will not download mods, launch the game, enable automation, or change gameSettings.xml.", "Import shared profile"))
            return;
        var profiles = (_settings.Profiles ?? [_settings.Server]).ToList();
        foreach (var imported in _pendingShare.Servers)
        {
            var profile = imported;
            if (profiles.Any(p => p.Id.Equals(profile.Id, StringComparison.OrdinalIgnoreCase)))
                profile = profile with { Id = profile.Id + "-" + Guid.NewGuid().ToString("N")[..4] };
            profiles.Add(profile);
        }
        _settings = AppState.Normalize(_settings with { Profiles = profiles });
        await _state.SaveAsync(_settings);
        if (_pendingShare.Community is { } community)
        {
            var document = await CommunityStore.LoadAsync();
            var next = community;
            if (document.Communities.Any(c => c.Id.Equals(next.Id, StringComparison.OrdinalIgnoreCase)))
                next = next with { Id = next.Id + "-" + Guid.NewGuid().ToString("N")[..4], Featured = false, ListingKind = CommunityListingKinds.User };
            await CommunityStore.SaveAsync(new(document.Communities.Append(next).ToList(), document.ActiveCommunityId));
        }
        _pendingShare = null;
        LoadSettings();
        await LoadCommunityAsync();
        SharePreview = "Imported the previewed profiles. Test a connection before synchronizing.";
        Message = SharePreview;
        _log.Write("community", "Imported shared profiles after preview and approval.");
    }

    private void RefreshMultiplayerPrep()
    {
        var community = Communities.FirstOrDefault(c => c.Id.Equals(SelectedCommunityId, StringComparison.OrdinalIgnoreCase));
        var summary = MultiplayerPreparation.Build(ServerName, Connection, _snapshot, _plan, GameVersionNote, community);
        MultiplayerPrepSummary = summary.Headline + Environment.NewLine + string.Join(Environment.NewLine, summary.Lines);
        if (_snapshot is not null)
            ModChangeExport = ManifestChangeHistoryStore.Compare(_previous, _snapshot, _plan) is { } comparison
                ? ModChangeSummary.Build(ServerName, comparison)
                : ModChangeExport;
        ImpulseStatusSummary = community is null ? ImpulseStatusSummary : BuildImpulseSummary(community);
    }

    [RelayCommand]
    private void CopyModChangeSummary()
    {
        try { Clipboard.SetText(ModChangeExport); Message = "Copied a sanitized mod change summary."; }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.ExternalException)
        { Message = "Windows could not copy the summary."; }
    }

    private void LoadDiscordSettings()
    {
        var discord = DiscordIntegrationSettings.Normalize(_settings.Discord);
        DiscordRichPresenceEnabled = discord.RichPresenceEnabled;
        DiscordShareServer = discord.ShareServerName;
        DiscordShareSync = discord.ShareSyncStatus;
        DiscordShareCommunity = discord.ShareCommunityName;
        DiscordShareMap = discord.ShareMapName;
        DiscordApplicationId = discord.ApplicationId;
        DiscordWebhookEnabled = discord.WebhookEnabled;
        DiscordNotifyManifest = discord.NotifyManifestChanges;
        DiscordNotifyMods = discord.NotifyNewMods;
        DiscordNotifyAvailability = discord.NotifyAvailability;
        DiscordNotifySyncCompleted = discord.NotifySyncCompleted;
        DiscordNotifySyncFailed = discord.NotifySyncFailed;
        DiscordNotifyAnnouncements = discord.NotifyAnnouncements;
        DiscordNotifyUpdates = discord.NotifyApplicationUpdates;
        DiscordNotifyMaintenance = discord.NotifyMaintenance;
        DiscordWebhookStatus = DiscordCredentials.HasWebhook ? "A Discord webhook is stored with Windows protection." : "No Discord webhook is stored.";
        DiscordPresenceStatus = DiscordPresenceClient.Status;
        RefreshPrivacySummary();
    }

    private DiscordIntegrationSettings ReadDiscordSettings() => DiscordIntegrationSettings.Normalize(new()
    {
        RichPresenceEnabled = DiscordRichPresenceEnabled,
        ShareServerName = DiscordShareServer,
        ShareSyncStatus = DiscordShareSync,
        ShareCommunityName = DiscordShareCommunity,
        ShareMapName = DiscordShareMap,
        ApplicationId = DiscordApplicationId,
        WebhookEnabled = DiscordWebhookEnabled,
        NotifyManifestChanges = DiscordNotifyManifest,
        NotifyNewMods = DiscordNotifyMods,
        NotifyAvailability = DiscordNotifyAvailability,
        NotifySyncCompleted = DiscordNotifySyncCompleted,
        NotifySyncFailed = DiscordNotifySyncFailed,
        NotifyAnnouncements = DiscordNotifyAnnouncements,
        NotifyApplicationUpdates = DiscordNotifyUpdates,
        NotifyMaintenance = DiscordNotifyMaintenance
    });

    private void RefreshPrivacySummary()
    {
        var discord = ReadDiscordSettings();
        PrivacySummary = string.Join(Environment.NewLine, new[]
        {
            "Community profiles stay on this computer unless you export a package.",
            discord.WebhookEnabled && DiscordCredentials.HasWebhook ? "Discord webhook notifications are enabled." : "Discord webhook notifications are off.",
            discord.RichPresenceEnabled ? "Discord Rich Presence is enabled with the selected privacy fields." : "Discord Rich Presence is off.",
            DiscordCredentials.HasWebhook ? "A webhook credential is stored." : "No webhook credential is stored.",
            "Local analytics stay on this computer. No advertising or account login is used."
        });
    }

    [RelayCommand]
    private async Task SaveDiscordSettingsAsync()
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(EnteredWebhook))
                DiscordCredentials.SaveWebhook(EnteredWebhook);
            EnteredWebhook = null;
            var discord = ReadDiscordSettings();
            _settings = AppState.Normalize(_settings with
            {
                Discord = discord,
                NotificationPreferences = (_settings.NotificationPreferences ?? new()) with { DiscordEnabled = discord.WebhookEnabled }
            });
            await _state.SaveAsync(_settings);
            LoadDiscordSettings();
            await UpdatePresenceAsync();
            Message = "Saved optional Discord and privacy settings.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or UpdaterException)
        {
            Message = error is UpdaterException update ? update.Message : "Discord settings could not be saved.";
        }
    }

    [RelayCommand]
    private async Task TestDiscordWebhookAsync()
    {
        var url = DiscordCredentials.ReadWebhook();
        if (url is null)
        {
            DiscordWebhookStatus = "Store a Discord webhook before testing.";
            return;
        }
        var payload = DiscordWebhook.Format("NanoFS25Updater test", "This is a user-requested webhook test.", "general");
        var result = await DiscordWebhooks.SendAsync(url, payload, CancellationToken.None);
        DiscordWebhookStatus = result.Ok ? "Webhook test delivered." : result.Detail;
        await new DiscordDeliveryStore(_state.DirectoryPath).AppendAsync(new(DateTimeOffset.UtcNow, "test", "Webhook test", result.Ok ? "delivered" : "failed", result.Detail));
        await RefreshDiscordHistoryAsync();
    }

    [RelayCommand]
    private async Task RemoveDiscordWebhookAsync()
    {
        DiscordCredentials.SaveWebhook(null);
        DiscordWebhookEnabled = false;
        await SaveDiscordSettingsAsync();
        DiscordWebhookStatus = "The Discord webhook was removed.";
    }

    private async Task RefreshDiscordHistoryAsync()
    {
        DiscordDeliveries.Clear();
        foreach (var row in (await new DiscordDeliveryStore(_state.DirectoryPath).ReadAsync()).Reverse())
            DiscordDeliveries.Add(row);
    }

    private async Task PublishDiscordAsync(string title, string body, string category)
    {
        try
        {
            var settings = DiscordIntegrationSettings.Normalize(_settings.Discord);
            if (!settings.WebhookEnabled || !DiscordWebhook.CategoryEnabled(settings, category)) return;
            var url = DiscordCredentials.ReadWebhook();
            if (url is null) return;
            var key = category + "\n" + title + "\n" + body;
            if (!_discordDedupe.Add(key)) return;
            var now = DateTimeOffset.UtcNow;
            _discordSends.RemoveAll(t => now - t > TimeSpan.FromMinutes(2));
            if (!DiscordWebhook.AllowSend(_discordSends, now)) return;
            var result = await DiscordWebhooks.SendAsync(url, DiscordWebhook.Format(title, body, category), CancellationToken.None);
            if (result.Ok) _discordSends.Add(now);
            await new DiscordDeliveryStore(_state.DirectoryPath).AppendAsync(new(now, category, title, result.Ok ? "delivered" : "failed", result.Detail));
        }
        catch (Exception error)
        {
            _log.Write("warning", "Discord webhook: " + (error.GetBaseException().Message ?? "unknown"));
        }
    }

    private async Task UpdatePresenceAsync()
    {
        var now = DateTimeOffset.UtcNow;
        if (now < _nextPresence) return;
        _nextPresence = now.AddSeconds(15);
        try
        {
            if (!SafeMode.AllowsDiscord(_safeMode))
            {
                DiscordPresenceStatus = "Discord Rich Presence is paused while safe mode is active.";
                return;
            }
            var community = Communities.FirstOrDefault(c => c.Id.Equals(SelectedCommunityId, StringComparison.OrdinalIgnoreCase));
            var activity = DiscordPresence.Compose(
                _settings.Discord,
                community?.Name,
                ServerName,
                MapName,
                _syncing ? "Synchronizing mods" : Readiness,
                GameDiscovery.IsRunning());
            await DiscordPresenceClient.PublishAsync(_settings.Discord, activity, CancellationToken.None);
            DiscordPresenceStatus = DiscordPresenceClient.Status;
        }
        catch (Exception error)
        {
            DiscordPresenceStatus = "Discord Rich Presence is unavailable. The updater continues normally.";
            _log.Write("warning", "Discord presence: " + (error.GetBaseException().Message ?? "unknown"));
        }
    }

    partial void OnCommunitySearchChanged(string value) => _ = SearchCommunitiesAsync();
    partial void OnAnnouncementFilterChanged(string value) => _ = RefreshAnnouncementsAsync(false);
}

public sealed record CommunityEventRow(string Id, string Name, string When, string Category, string Description, string Url)
{
    public static CommunityEventRow From(CommunityEvent item) =>
        new(item.Id, item.Name, CommunityEvents.Display(item), item.Category, item.Description, item.Url);
}
