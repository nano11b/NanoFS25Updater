# NanoFS25Updater 1.3.0 development report

**Branch:** `cursor/v1.3.0-overhaul-81f1`  
**PR:** https://github.com/nano11b/NanoFS25Updater/pull/13  
**Baseline:** 1.2.3 (`main`)  
**Report date:** 2026-12-18 (America/New_York)

## Summary

Version 1.3.0 is a substantial overhaul of Nano’s Easy Updater for FS25 Servers: stronger sync policy, multi-profile foundations, readiness-driven UI, safer downloads, Settings IA, and expanded tests/docs — while preserving Impulse101 defaults, GIANTS archive hashing, Seven Labs release trust, DPAPI credentials, CollectionViewSource NRE fixes, and December holiday lights.

## Changes completed

### Stability and architecture
- Settings `SchemaVersion` + `Profiles[]` / `ActiveProfileId` migration from 1.2.x single-server documents
- Typed `ReadinessState` / `StatusTone` shell badges
- Per-item download failure recording; desktop `PackFallbackMode.Confirm` before multi-gig pack fallback
- Persistent HTTP 5xx → `IOException` so offline cache can engage
- Feed-code scoping (`NANOFS25_FEED_CODE` only for Impulse101; others use profile-scoped vars)

### Synchronization engine
- Per-archive resume keys (`TransferKeys.ForArchive`)
- Shared `BandwidthGate` token bucket across concurrent downloads
- `RangeCapability` tracking; drain partials when origins ignore Range
- EWMA transfer speeds + aggregate ETA
- Faster ZIP CRC via `System.IO.Hashing.Crc32`
- Parallel inventory inspect (bounded 1–4 workers) + scan progress callback
- Batched activity-log writes

### UI / product
- Named agriculture theme token map (dark/light/system)
- Dashboard readiness summary + Open Mods Folder + Join Server (launch + clipboard)
- Mod Manager: Needs attention filter, detail explanations, empty states
- Downloads: active / pending / failed / completed queues
- Server: latency, feed freshness/stale markers, connection history
- Server profiles: switch / duplicate / import / export (no secrets)
- Settings IA: General, Appearance, FS25, Server Profiles, Downloads, Synchronization, Backups and Storage, Notifications, Application Updates, Advanced, Diagnostics
- Opt-in backup retention + integrity verification
- Notification dedupe (10-minute window)
- Holiday lights: resize debounce (BitmapCache removed in 1.3.1; caused black client area — see STARTUP_REGRESSION_REPORT.md)
- DPI-safer window minimums; themed scroll/tooltip polish

### Security documentation
- Expanded HTTP feed trust limits, TLS never disabled, Range drain, DPAPI scoping, opt-in autosync constraints (`docs/SECURITY.md`)

## Files and components (high level)

| Area | Key paths |
| --- | --- |
| Roadmap | `docs/OVERHAUL_1.3.0.md` |
| Core sync/transfer | `Synchronization.cs`, `Transfers.cs`, `BandwidthGate.cs`, `Inventory.cs`, `Readiness.cs`, `ServerFreshness.cs`, `ProfileImport.cs` |
| State / updates | `AppState.cs`, `ApplicationUpdates.cs`, `ReleaseTrust.cs` |
| App UI / VM | `MainViewModel.cs`, `Configuration.cs`, `Operations.cs`, `ServerProfileCommands.cs`, `Pages.xaml`, `Styles.xaml`, `MainWindow.xaml`, `HolidayLightsOverlay.cs` |
| Tests | Unit + integration expansions under `tests/` |

## New functionality
- Multi-server profile store with import/export
- Pack-fallback confirmation gate
- Shared bandwidth limiting
- Feed freshness / latency presentation
- Backup retention policy (default: keep forever)
- Diagnostics Settings category

## Bugs fixed / regressions guarded
- Preserved CollectionViewSource field roots (1.2.1/1.2.2 NRE)
- Preserved Settings style declaration order (1.1.1)
- Offline cache catch path for lasting 5xx
- SettingsDisplayName separated from live feed ServerName to avoid dirtying settings on check

## Performance improvements
- Parallel inventory hashing/inspect
- Shared bandwidth gate (accurate global cap vs static per-slot split)
- EWMA speeds for better ETA
- Hardware CRC32 for ZIP payloads
- Debounced holiday-light rebuilds
- Batched activity log I/O

**Measured (Release, this agent):** unit suite ~1–2s (95+ tests), integration ~3–4s (23+ tests), App build ~2s. Windows cold-start / large-mod-folder timings remain a desktop checklist item.

## Security improvements
- No TLS weakening; HTTPS required for app updates
- Range resume only with strong ETag + validated 206
- Profile export/import never carries feed codes
- Documented HTTP checksum ≠ authenticated delivery

## Tests executed

| Suite | Result |
| --- | --- |
| Unit (`NanoFS25Updater.UnitTests`) | **95 passed** (BandwidthGate, ProfileImport, ServerFreshness, migration, GIANTS hash, readiness, TransferKeys, CollectionViewSource/style guards, …) |
| Integration (`NanoFS25Updater.IntegrationTests`) | **23 passed** (includes pack deny/confirm, game-running guard, backup prune) |
| App Release build | Succeeded, 0 warnings |

Do not claim Windows desktop DPI/theme matrix passed until executed on Windows.

## Known limitations
- FS25 has no documented connect-by-IP/name launch API; Join Server = launch + clipboard
- Many dedicated servers still serve mods over HTTP; checksums are integrity, not authenticity
- Pause without Range support drains and restarts incomplete archives
- Persisted download queue state machine not fully implemented
- Multi-select backup restore UI not finished
- Update-server Worker / production KV not modified in this overhaul

## Outstanding issues
- Full Windows DPI / theme / window-size manual checklist
- Optional: multi-select restore; richer persisted transfer jobs
- Publish GitHub release + update-server manifest only after explicit approval

## Build and release instructions

```powershell
# Windows
./scripts/Build.ps1
./scripts/Release.ps1
# Artifacts under artifacts/v1.3.0 — do not publish without approval
```

```bash
# Linux (compile/test; WPF cannot run)
dotnet build NanoFS25Updater.slnx -c Release
dotnet test NanoFS25Updater.slnx -c Release
dotnet build src/NanoFS25Updater.App/NanoFS25Updater.App.csproj -c Release
```

Signed update manifests: `scripts/New-UpdateManifest.ps1` with the private key **outside** the repo. Default client endpoint remains `https://updates.seven-labs.com`. **Do not deploy** Worker/KV changes without authorization.
