# NanoFS25Updater 1.5.0 test report

**Version:** 1.5.0 development build  
**Environment:** Linux cloud agent, .NET SDK 10.0.405  
**Report date:** 2026-12-19 (America/New_York)

## Automated results

| Suite | Result |
| --- | --- |
| Debug App + CLI build | **Pass** — 0 warnings / 0 errors |
| Release App + CLI build | **Pass** — 0 warnings / 0 errors |
| Unit (`NanoFS25Updater.UnitTests`) | **Pass** — 163 tests (Release) |
| Integration (`NanoFS25Updater.IntegrationTests`) | **Pass** — 23 tests (Release) |
| CLI smoke (`profiles`, `health`, `jobs`, `cache-stats`, `--help`) | **Pass** on Linux with isolated `NANOFS25_DATA` |
| win-x64 self-contained publish (App + CLI) | **Pass** — portable ZIP under `artifacts/v1.5.0-preview/` (gitignored) |
| Inno Setup installer | **Not run** — ISCC unavailable on this Linux host |
| Portable EXE launch | **Not run** — Windows desktop required |

Portable preview SHA-256 (unsigned local agent build): `843528170b49a299bd759650eb7e391b9618d9574be4dae318044bb783247813`

New unit coverage includes automation authorization and cooldown, job conflicts, missed-schedule catch-up, quiet hours, DST-safe next-run hour, sync planner reuse, manifest comparison honesty, health findings, adaptive concurrency, notification quiet hours, presets, launch warnings, dashboard recommendations, activity redaction, schema 3 migration backup, integrity missing-file detection, cleanup revalidation, monitoring honesty labels, and navigation/source smoke for the new pages.

## Baseline (1.4.0 on `main` before this branch)

| Suite | Result |
| --- | --- |
| Debug / Release builds | Pass |
| Unit | 138 passed |
| Integration | 23 passed |

## Security pass

| Area | Status |
| --- | --- |
| DPAPI feed codes | Unchanged |
| ZIP / path / reparse guards | Unchanged; cache reuse still re-hashes |
| ReleaseTrust RSA-PSS/SHA-256 | Unchanged |
| Automation | Cannot execute shell commands; file changes need permission flags |
| Holiday overlay | Source tests still assert no `BitmapCache` |
| Notifications | Discord forced off in preference normalization |

## Performance

| Item | Result |
| --- | --- |
| Startup waits on network before first paint | Not introduced — async init after show preserved |
| Unit suite wall time | ~1 s |
| Integration suite wall time | ~3 s |
| Windows cold start / UI FPS / large mods folder | **Not measured** (no Windows desktop host) |
| Local analytics | Records startup-ms and server-latency-ms on disk only |

Linux compile is not a substitute for Windows UI timing.

## Windows visual and upgrade matrix

| Check | Status |
| --- | --- |
| Fresh install UI walkthrough | **Gap** — requires Windows desktop |
| Upgrade 1.4.x → 1.5.0 | **Gap** — migration unit-tested; GUI upgrade not run |
| Every navigation page, themes, holiday lights, tray | **Gap** — source/XAML compiled; not visually verified |
| Installer | **Gap** — Inno Setup not available here |
| UI Automation smoke | **Gap** |

**Release gate:** human Windows verification remains required. Do not claim those tests passed.

## Manual checklist (for desktop verifier)

1. Fresh start: shell renders immediately; no black client area with holiday lights on in December.
2. Open Health Center, Automation, Scheduler, Statistics, and existing 1.4.0 pages.
3. Add a disabled automation rule, test it, enable it only after granting permissions.
4. Preview sync and confirm planner counts match the Mod Manager.
5. Launch modes: Check and Launch; confirm the updater still tells you to join from Multiplayer → Join Game.
6. Apply Balanced preset; confirm AutoSync stays off.
7. Upgrade a 1.4.0 data folder and confirm profiles, theme, and feed code remain.
