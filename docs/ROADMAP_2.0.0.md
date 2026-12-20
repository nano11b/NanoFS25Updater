# NanoFS25Updater 2.0.0 — Next-Generation FS25 Companion Platform

**Branch:** `feature/v2.0.0-next-generation-platform`  
**Baseline:** published 1.6.0 on `main` (`63a5a0e`, tag `v1.6.0`)  
**Schema:** 4 → 5

## Audit findings

- Application version on `main` is **1.6.0**. No open GitHub issues or pull requests.
- 1.3.0–1.6.0 functionality is present, including Community Hub, shareable packages, announcements, events, and opt-in Discord.
- Persistence remains JSON/JSONL. SQLite is not used and is not introduced.
- Impulse 101 public URLs remain `https://impulse101.cc/`, `https://impulse101.cc/servers/`, and `https://impulse101.cc/api/fs25/`. No authorized administration, announcement, event, or Discord invitation API was found.
- Windows visual verification of the published 1.6.0 application was not possible on this Linux agent.
- 1.6.0 still lacked a log analyzer, mod inspector, compatibility page, server comparison, Recovery Center, safe mode, and Game Launcher page.

## Mandatory

| Area | 2.0.0 work |
| --- | --- |
| Command center | Dashboard keeps real state and adds optional event/storage cards |
| Game Launcher | Dedicated page over existing launch modes; no automatic multiplayer join |
| Compatibility | Static `modDesc.xml` inspection, declared dependencies, verified vs suspected findings |
| Mod Inspector | Read-only ZIP metadata, checksums, Lua listing without execution |
| Game Log Analyzer | Supported FS25 patterns, search/filter, sanitized export, no upload |
| Server comparison | Cached snapshot comparison for two configured profiles |
| Recovery Center | Pending journals, restore points, backup integrity; not savegame backups |
| Storage cleanup preview | Reference-aware; missing index does not authorize deletion |
| Safe mode | `--safe-mode` temporarily disables optional integrations, holiday lights, and background automation |
| Navigation | Home / Servers / Mods / Community / Automation / Tools / Management / Application |
| Schema 5 | Dashboard card visibility; previous settings preserved with a backup |
| CLI | `inspect`, `logs`, `compare`, `recovery`, `compatibility` plus existing verbs |

## Optional

- Dashboard card hiding for community, events, health, and storage.
- CLI `--safe-mode` is accepted for compatibility. The CLI already skips Discord and holiday lights.

## Deferred

- Server administration / restart controls: no officially supported authorized API.
- Runtime third-party plugins.
- Discord Social SDK native package and any Seven Labs Discord application registration.
- Hosted public server directory.
- Direct in-game multiplayer join.
- Automatic `gameSettings.xml` rewrite on server switch.
- Savegame backup/restore.
- Chart library.
- Windows Task Scheduler / wake timers.
- Authenticode signing and production publish of 2.0.0.

## Safety rules

- Community and Discord features stay optional.
- Imported profiles never download mods, launch the game, enable automation, or edit `gameSettings.xml`.
- Do not publish 2.0.0 or change `https://updates.seven-labs.com` without authorization.
