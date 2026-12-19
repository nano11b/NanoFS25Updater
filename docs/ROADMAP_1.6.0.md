# NanoFS25Updater 1.6.0 — Community Integration & Connectivity

**Branch:** `feature/v1.6.0-community-integration`  
**Baseline:** published 1.5.0 on `main` (`f2476cd`)  
**Schema:** 3 → 4

## Audit findings

- Application version is **1.5.0**. No open GitHub issues.
- 1.3.0–1.5.0 functionality is present: multi-server profiles, Mod Library, shared cache, automation, scheduler, Health Center, schema 3 migration, and 1.3.1 black-screen guards.
- Discord remains forced off in 1.5.0. There is no Community Hub, announcement feed, event calendar, or shareable `.nanofs25server` / `.nanofs25community` package.
- Persistence is JSON/JSONL. SQLite is not used and is not introduced.
- Impulse 101 public URLs already used by the updater: `https://impulse101.cc/`, `https://impulse101.cc/servers/`, and `https://impulse101.cc/api/fs25/` (`stats.php`, `map.php`). No authorized announcements, events, or Discord invitation API was found. Community services that are unavailable must stay empty rather than invented.
- Baseline on this agent: Debug/Release App and Release CLI builds succeeded with 0 warnings. **163** unit tests and **23** integration tests passed.
- Windows visual verification of the published 1.5.0 application was not possible on this Linux agent.

## Implementation backlog

| Area | 1.6.0 work | Status target |
| --- | --- | --- |
| Community Hub | Local community profiles, Impulse 101 featured default, CRUD, favorites, search, associated servers, user-opened links | Mandatory |
| Impulse 101 page | Reuse existing public status feed for availability, map, mods, readiness, and observed changes | Mandatory |
| Shareable profiles | Versioned non-secret packages, preview, duplicate detection, explicit import approval | Mandatory |
| Announcements | User-configured JSON/RSS, sanitization, cache timestamps, unread/pin/dismiss | Mandatory |
| Events | Local and user-configured events, time-zone/DST display, local reminders only | Mandatory |
| Server directory | Local/user-added/featured/listed distinction and provider contract; no fake hosted directory | Mandatory |
| Multiplayer coordination | Prepare-server summary from existing checks; no automatic multiplayer join | Mandatory |
| Discord invites | Open only on user action after URL validation | Mandatory |
| Discord webhooks | Opt-in, DPAPI, rate limit, retry, dedupe, delivery history | Mandatory |
| Discord Rich Presence | Opt-in desktop RPC with user-supplied application ID; independent failure | Mandatory if Discord client RPC is available; otherwise document |
| Branding | Optional community accent/logo with size and format limits; Seven Labs identity preserved | Mandatory |
| Privacy center | Settings section listing integrations, destinations, and stored credential presence | Mandatory |
| Direct multiplayer join | No officially supported tested mechanism | Deferred |
| Discord bot / Social SDK account login | Not required for player use; no privileged credentials in the desktop app | Deferred |
| Hosted Seven Labs directory | No authorized directory service | Deferred |
| Live Discord posting during development | Requires Sam authorization | Deferred |

## Safety rules

- Community features are optional. The updater remains usable without Discord, Impulse 101 membership, or a Seven Labs account.
- Imported profiles never download mods, launch the game, enable automation, or edit `gameSettings.xml`.
- Community HTTP, Discord, and image downloads run off the UI dispatcher and never block Dashboard render.
- Existing GIANTS hash, SHA-256, DPAPI, and ReleaseTrust controls stay in force.
- Do not publish 1.6.0 or change `https://updates.seven-labs.com` without authorization.
