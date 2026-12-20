# Changelog

## 2.0.0

- **Next-Generation FS25 Companion Platform:** Game Launcher page, Compatibility analysis from declared `modDesc.xml` metadata, read-only Mod Inspector, Game Log Analyzer, server comparison from cached snapshots, Recovery Center, reference-aware storage cleanup preview, and `--safe-mode` startup isolation.
- Navigation regrouped into Home, Servers, Mods, Community, Automation, Tools, Management, and Application. Optional Dashboard cards can be hidden in Settings.
- Settings schema 5 migration with a recoverable backup of the previous `settings.json`. CLI adds `inspect`, `logs`, `compare`, `recovery`, and `compatibility`.
- Preserved 1.6.0 community integration, GIANTS hash, SHA-256, DPAPI, and ReleaseTrust verification.

## 1.6.0

- **Community Integration & Connectivity:** optional Community Hub with Impulse 101 as the featured default, local community profiles, announcements from authorized JSON/RSS feeds, a local event calendar, a local server directory, shareable `.nanofs25server` / `.nanofs25community` packages, multiplayer preparation summaries, and a Privacy and Integrations settings section.
- Optional Discord invitation links, DPAPI-protected webhooks, and Rich Presence through the Discord desktop client. All Discord features stay off until enabled.
- Settings schema 4 migration with a recoverable backup of the previous `settings.json`. CLI adds `communities`, `announcements`, and `events`.

## 1.5.0

- **Intelligent automation and reliability:** rule-based automation with explicit file-change permissions, maintenance scheduler with single missed-job catch-up, Health Center and safe repairs, sync planner, adaptive download concurrency, integrity scan, launch preparation modes, Dashboard recommended actions, configuration presets, local statistics, schema 3 settings migration, and CLI inspection commands (`profiles`, `readiness`, `health`, `jobs`, `cache-stats`, `activity`).
- Preserved 1.4.0 multi-server tools, shared cache, history honesty labels, and 1.3.1 startup guards.

## 1.4.0

- **Advanced Server Management & Intelligence:** multi-server favorites/groups/reorder/default, Servers browser with cached status, switch sync preview (no automatic `gameSettings.xml` edits), Mod Library, shared SHA-256 content-addressed cache, named mod collections, Storage page, server history (24h/7d/30d) with honest uptime labels, fingerprint change list, and Dashboard readiness checklist.
- **Automation & usability:** sync schedule modes (`off` / `interval` / `daily` / `weekly`) with optional maintenance windows, in-app notification center, desktop sync dry-run preview, and grouped sidebar navigation (Overview / Mods / Management / App).
- Preserved 1.3.1 startup guards (no `BitmapCache` on the holiday overlay; startup milestones; ContentRendered shell check).

## 1.3.1

- Fixed a critical startup black-screen regression where holiday lighting used `BitmapCache` on a full-window overlay, which could leave the WPF client area unrendered (native title bar still visible). See `docs/STARTUP_REGRESSION_REPORT.md`.
- Registered readiness tone brushes in `Styles.xaml` before page templates merge, and added startup milestone logging plus a shell render check.

## 1.3.0

- Major overhaul: readiness tones, multi-server profiles (switch/duplicate/import/export), Settings category IA, dashboard readiness, Downloads queues, server latency/freshness markers, Join Server clipboard helper, and Needs attention mod filter. See `docs/OVERHAUL_1.3.0.md` and `docs/DEVELOPMENT_REPORT_1.3.0.md`.
- Safer synchronization: pack-fallback confirmation, per-archive resume keys, shared bandwidth gate, Range drain messaging, parallel inventory scans, EWMA speeds, batched activity logs, and opt-in backup retention with integrity checks.
- Hardened offline cache for lasting HTTP 5xx, scoped feed codes per profile, expanded HTTP trust documentation, DPI-safer shell minimums, and debounced holiday lighting.

## 1.2.3

- Added an Advanced Settings option for holiday lighting that frames the updater window with animated Christmas lights during December.
- Enabled signed application auto-updates by default against the Seven Labs update server at `https://updates.seven-labs.com`, shipping the release trust public key with the client.

## 1.2.2

- Fixed startup `NullReferenceException` caused by garbage-collecting temporary transfer `CollectionViewSource` instances, which also closed the app when busy commands refreshed download views.
- Added a process-wide unhandled exception handler so unexpected errors surface in the UI instead of terminating the process.
- Hardened settings normalization for blank server provider/display name values and ignored invalid transfer-history rows.

## 1.2.1

- Added Settings category filters, Backups search/summary/open-folder, Activity search/filter/copy with local times, Help/About polish, and dismissible in-app notification banners.
- Improved DataGrid virtualization and deferred scrolling, guarded duplicate server refreshes while busy, and expanded style/regression tests.

## 1.2.0

- Expanded the shared dark/light theme with Success, Warning, Info, Focus, Elevated, and Sidebar tokens, plus reusable button, ComboBox, badge, banner, and empty-state styles.
- Split the shell status header into independent server, sync, download, game install, and application-update labels.
- Modernized Dashboard, Server, Mod Manager, and Downloads with clearer sections, clickable readiness cards, human-readable sizes, and separate active versus history downloads.
- Decoded double-encoded GIANTS feed text in server and map names, and ignored untrusted PE product versions such as `10.0.0.0`.

## 1.1.1

- Fixed Settings closing the application by declaring the shared text styles before the Settings styles that use them.

## 1.1.0

- Reorganized Settings into game installation, profile, mods directory, server, and advanced sections, with unsaved-change tracking and a status-feed connection test.
- Compared multi-part mod versions by numeric segments, treating omitted trailing parts as zero.
- Treated a matching archive checksum as up to date even when the version text is formatted differently.
- Read the installed game version from the executable version resource and warned when it differs from the server version.
- Classified Xbox and Microsoft Store install locations and noted when those editions should be started from their platform client.
- Retried transient server reads, and showed the last successful manifest when the server cannot be reached. Synchronization still requires a live server response.
- Recovered from unreadable settings by keeping the invalid file and loading safe defaults.
- Kept generated child paths inside the selected directory.
- Defaulted new installations to the dark theme. Saved theme choices are unchanged.
- Added GitHub Actions build and test jobs, plus issue and pull request templates.

## 1.0.2

- Connects the built-in Impulse 101 server profile to a credential-free HTTPS manifest and map API.
- Preserves direct authenticated feeds for custom GIANTS servers.

## 1.0.1

- Fixed the desktop comparison refresh after checking or synchronizing a populated mods folder.
- Kept periodic checks on their configured schedule when the server responds but a local refresh fails.
- Included error source names in sanitized diagnostics.

## 1.0.0

- Introduced the Windows desktop updater, setup wizard, live server dashboard, mod manager, download controls, backups and diagnostics.
- Added GIANTS public ZIP discovery, complete-pack fallback, GIANTS archive checksums, SHA-256 copy verification and recoverable replacement.
- Added Steam, standalone and available platform installation detection, custom FS25 profiles, game launch and scheduled checks within the running desktop app.
- Added a CLI, xUnit suites, a signed-release update client, and Windows x64 installer and portable packaging scripts.

