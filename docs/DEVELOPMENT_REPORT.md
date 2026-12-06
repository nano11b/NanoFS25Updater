# Nano’s Easy Updater 1.0.0 development report

## Delivered

The Windows desktop updater, CLI, provider layer, and synchronization engine are available in this workspace. The desktop app includes a seven-step setup wizard, dashboard, server and map information, searchable mod and download tables, recoverable backups, diagnostics, light and dark themes, and optional tray and background behavior. The CLI uses the same comparison, transfer, and installation code. The app leaves personal ZIPs in place by default, with explicitly confirmed archive and restore actions.

The build uses C# and .NET 10, WPF and CommunityToolkit.Mvvm, Microsoft dependency injection, streamed HTTP, local JSON state, and xUnit. The synchronization, ZIP, and checksumming code runs independently of WPF. Seven Labs branding and Windows icon sizes use original image assets.

## Live server verification

On December 6, 2026, the live feed reported **Impulse101 - NYC**, **The Alps**, game version **1.25.1.0**, and **100 active entries**. Three entries were platform DLC. Public listing discovery deduplicated 194 links into 97 individual ZIP routes. The exact values can change on the live server.

- The stats XML exposed the server name, game identifier, game version, map name, overview filename and map size, day time, slot counts, and mod ID, author, version, title and hash. Player names and detailed gameplay data are outside the app’s display and diagnostics.
- The JPEG endpoint responded successfully. Career, vehicle, and economy endpoints returned XML with `careerSavegame`, `vehicles`, and `economy` roots.
- Three live ZIP samples matched the GIANTS digest calculated as MD5 over the original ZIP bytes followed by the filename stem in UTF-8. Ordinary MD5 matched none of those samples. The packaged workflow uses the GIANTS comparison and independently checks SHA-256 during installation and restoration.
- The small `FS25_InGameDashboard.zip` passed the CLI’s live archive validation and comparison against the active manifest. The live complete pack was probed only for headers. It advertised approximately 4.55 GB, declined HEAD and did not honor a byte-range request. The individual route also ignored the range probe. Full pack extraction, original ZIP preservation, fallback, and cache reuse were tested with fixtures.
- No server changes, production pack transfer, live multiplayer join, or changes to existing FS25 mod folders or savegames were made during verification.

See the [server configuration](SERVER_CONFIGURATION.md) and [synchronization](SYNCHRONIZATION.md) documentation for the complete field and endpoint inventory.

## Verification

- Release solution build completed with zero warnings and zero errors. NuGet’s advisory check reported no vulnerable packages from the configured sources.
- All 46 deterministic tests passed, including standard ZIP and ZIP64 pack fixtures. The suites cover settings and path discovery, malformed XML, checksum mismatches, DLC evidence, HTTP errors and cancellations, partial requests, ZIP traversal and file collisions, concurrent server changes, game-running refusal, install failures, backup and restart recovery, and application update verification.
- Windows UI Automation verified first-run setup and navigated Dashboard, Server, Mod Manager, Downloads, Backups, Activity, Settings, Help and Support, and About in the installed build. Manual display review used the Windows development host. Wider Windows 10, high-DPI, tablet, alternate storefront and network-share validation remains open.
- Steam discovery found the installation on the secondary drive. An explicitly chosen local profile resolved to its existing mods folder in a read-only check. DLC verification uses the gaming profile's recent FS25 log and asset timestamps. Marketplace entitlements remain managed by the platform.

## Distribution

Build outputs are under `artifacts/v1.0.0`:

- `NanoFS25Updater-Setup-win-x64.exe`
- `NanoFS25Updater-Portable-win-x64.zip`
- `SHA256SUMS.txt`

The installer and package include the desktop app, the CLI and the Windows x64 runtime. Verified both artifacts against SHA256SUMS.txt, started the portable CLI, and smoke-tested a clean install, same-version upgrade and uninstall in an isolated folder. Uninstall preserved the test application data. The installer was generated with Inno Setup 6.7.3 using the compiler’s non-commercial license. Review its licensing before using the artifacts commercially.

## Administrator configuration and remaining validation

Give players the read-only feed code through a private channel. The default server is selected automatically, and the code is provisioned separately. The packages are unsigned and the production application-update channel and public signing key are not provisioned. Configure those through the [release process](RELEASE_PROCESS.md) before deploying an authenticated public application-update channel.

The server is reachable over HTTP. A valid feed checksum indicates a match with the server response, while an HTTPS endpoint or separately signed server manifest is needed to authenticate mod delivery. The actual full-pack download, licensed platform DLC on player accounts, Steam launch through to a successful multiplayer join, and real production update deployment remain unverified. Store and Xbox editions can require launching from their own app.

Future improvements include independent signatures for mod manifests, more isolated server-profile controls, provider support for HTTPS, and a larger Windows compatibility test matrix.


## Impulse101 live follow-up for 1.0.1

The installed app synchronized a clean, isolated profile against the live server. It installed and verified 97 mod ZIPs through individual public download routes. A deliberate same-version checksum mismatch was detected. The desktop synchronization restored the exact original bytes and verified the backup, and the comparison refresh fix shipped in 1.0.1. Steam launched FS25 with the isolated profile, and a subsequent installed CLI check verified all 100 entries, including three DLCs, with zero bytes pending.

FS25 opened the multiplayer browser using the test profile. The final server join was skipped at the operator's request. The temporary Steam launch options and per-game Steam Cloud setting were restored. No ordinary save files or mods showed a write during the test. Steam refreshed its own Auto-Cloud marker files in the default savegame directories.
