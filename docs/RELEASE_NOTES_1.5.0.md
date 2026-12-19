# Nano’s Easy Updater for FS25 Servers — 1.5.0

**Intelligent Automation & Reliability Update** (development build — not published)

## Highlights

- Rule-based automation with explicit permissions, cooldown, and no shell execution.
- Scheduler for health, integrity, cache preview, server checks, and authorized sync. Missed jobs catch up at most once.
- Health Center with safe repairs and recovery-point backups.
- Intelligent sync planner, adaptive download concurrency, and bounded retries.
- Manifest change history that reports observed server-list changes without inventing changelogs.
- Smart launch modes, Dashboard recommended actions, configuration presets, and local-only statistics.
- Settings schema 3 migration with a recoverable backup of the previous `settings.json`.

## Important notes

- Automatic file changes still require your authorization, a live check, free space, and a closed game.
- History and monitoring counts are observations while the updater was running, not guaranteed uptime or in-game ping.
- Discord and other external notification providers stay disabled.
- This development build is not a production release. Do not treat it as published on GitHub or updates.seven-labs.com.

## Upgrade

Install or extract over 1.4.x. Settings, profiles, DPAPI credentials, caches, backups, themes, and history are preserved. The first launch writes schema 3 and keeps `settings.json.schema2.bak` when upgrading from schema 2.
