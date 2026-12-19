# Architecture

| Project | Responsibility |
| --- | --- |
| Core | Models, path and ZIP validation, inventory and checksums, transport, synchronization, backups, recovery, automation, scheduling, health, planning, local analytics, and community profile/feed/share contracts |
| ServerProviders | Dedicated-server provider interface implementation, GIANTS XML and public listing discovery |
| Infrastructure | Windows game discovery and launch, profile editing, local state, credentials, activity and diagnostics, application-update client, community stores, and optional Discord webhook/presence clients |
| App | WPF, CommunityToolkit.Mvvm, setup, dashboard, management and tray |
| CLI | Command-line access to the same services and synchronization engine |
| UnitTests and IntegrationTests | Deterministic fixtures, HTTP fakes, Windows filesystem behavior |

`IServerProvider` accepts a `ServerProfile` and returns a server snapshot, catalog of download routes, map bytes and optional savegame summary. Core uses the active list to prepare a comparison. A sync job streams and validates required archives, checks the server again, installs through staging, and refreshes the snapshot and inventory. Progress and cancellation cross the UI and CLI boundaries without depending on either client.

`UpdaterServices` composes the provider and client using Microsoft.Extensions.DependencyInjection. Add a provider by implementing the interface and registering the profile's provider identifier. Keep credentials and provider-specific URLs outside main program flow. Store provider options in the profile. The reusable engine targets .NET 10 independently of WPF.

State defaults to `%LOCALAPPDATA%\Seven Labs\NanoFS25Updater`. Profile metadata, transfers, backups and cache use a key derived from the profile identity, server origin and selected folder. Each profile can have a distinct local directory while the engine coordinates operations for a shared directory. A future profile manager can switch these inputs before any user-authorized FS25 settings change. Configurable `NANOFS25_DATA` enables isolated development and portable state.

Core has no game-UI or Windows registry dependency. Platform discovery and launch are infrastructure concerns. GitHub or Seven Labs release distribution uses the signed manifest contract, independent of the dedicated-server provider.

Installed game versions are read from the PE version resource of the detected executable. Mod versions are compared as dotted numeric segments, with missing trailing segments treated as zero. A matching published checksum marks an archive up to date. When the status feed cannot be reached, the last successful manifest can be shown for comparison. Installation still requires a fresh server response.

Xbox installs are recognized under `XboxGames`. Microsoft Store installs are recognized under `WindowsApps` or `ModifiableWindowsApps` when those folders are readable. The updater does not download game binaries or apply platform updates.

Community profiles, announcement caches, events, and optional Discord settings are stored beside the existing JSON app-data files. 2.0.0 adds Core services for descriptor inspection, compatibility findings, game-log analysis, server comparison, recovery aggregation, reference-aware storage preview, and process-local safe mode. `ICommunityAnnouncementProvider`, `ICommunityEventProvider`, `ICommunityDirectoryProvider`, and `INotificationDeliveryProvider` keep external integrations outside the synchronization engine. Failures in those providers do not block startup or mod installation.

