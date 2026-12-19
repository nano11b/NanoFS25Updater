# NanoFS25Updater 1.6.0 development report

**Branch:** `feature/v1.6.0-community-integration`  
**Baseline:** published 1.5.0 on `main` (`f2476cd`)  
**Status:** development build, not published

## Executive summary

Version 1.6.0 adds optional community integration on top of the 1.5.0 updater. Players can keep using Impulse101 - NYC synchronization with no Discord account, no Seven Labs account, and no extra community setup. Community Hub, announcements, events, shareable packages, and Discord options were implemented as local, independently failing features.

## Audit

- Latest stable version at the start of work: **1.5.0**.
- Open GitHub issues: none.
- Baseline builds succeeded with 0 warnings. Baseline tests: **163** unit, **23** integration.
- After 1.6.0: Release App/CLI builds succeeded with 0 warnings. Tests: **178** unit, **23** integration.
- 1.3.1 black-screen guards were preserved: no `BitmapCache` on the holiday overlay, ContentRendered shell check, and CollectionViewSource roots.
- Impulse 101 public website and status feed URLs were reused. No authorized announcements, events, or Discord invitation was found, so none were hardcoded.
- Windows visual verification of the published 1.5.0 application could not be run on this Linux agent.

## Completed features

- Community Hub with Impulse 101 featured default, add/edit/remove/favorite/search/switch, associated servers, and user-opened website/Discord links.
- Impulse 101 Hub summary from the existing live snapshot.
- Local server directory with user/featured/listed labels and no fake hosted listings.
- Shareable `.nanofs25server` and `.nanofs25community` packages with preview, secret rejection, and explicit import approval.
- Announcement JSON/RSS parsing, sanitization, cache timestamps, unread/pin/dismiss.
- Local events, optional JSON event feeds, time-zone display, and local reminders.
- Multiplayer preparation summary and sanitized mod-change export. No automatic multiplayer join.
- Optional Discord invitations, DPAPI webhooks, rate-limited delivery, and desktop Rich Presence with privacy controls.
- Privacy and Integrations settings section.
- Schema 4 migration.
- CLI `communities`, `announcements`, and `events`.

## Deferred

- Direct multiplayer join.
- Discord bot and Social SDK account login.
- Bundled Seven Labs Discord application ID / Social SDK native package.
- Hosted Seven Labs public directory.
- Automatic `gameSettings.xml` rewrite on server switch.
- Live Discord posting during development.
- Windows GUI screenshots, installer visual upgrade, and tray verification on a real desktop.
- Local unpublished packages were produced under `artifacts/v1.6.0/`. They were not uploaded or installed on Windows.

## Architecture

Core gained community models, URL validation, sanitization, feed parsers, share-package validation, Discord payload helpers, directory composition, and multiplayer preparation summaries. Infrastructure gained JSON stores, bounded community HTTP, DPAPI webhook storage, webhook delivery, and Discord desktop IPC. The WPF app added Community pages and a Privacy settings category. Synchronization, hashing, and release trust were not rewritten.

## Security

Imported packages are untrusted. Feed HTML is reduced to text. Webhook URLs are credentials. Community branding images are format- and size-checked. External integrations stay optional.

## Known limitations

- This Linux agent cannot launch the WPF UI. Windows visual testing remains a release gate.
- Impulse 101 announcements, events, and Discord invitation are user-configured because no authorized public feed was available.
- Rich Presence requires a running Discord desktop client and a user-supplied application ID.
- Community logo import stores a validated local file; remote community image download is not performed automatically.

## Build instructions

Windows: `./scripts/Build.ps1` then `./scripts/Release.ps1`.  
Linux: compile App/CLI and run unit + integration tests as in the README.

## Release readiness

Development work is ready for review. Do not merge, publish, or change `https://updates.seven-labs.com` until Sam authorizes a ship and Windows GUI verification is complete.
