# NanoFS25Updater 1.4.0 test report

**Version:** 1.4.0  
**Environment:** Linux cloud agent (dotnet SDK), UTC machine clock; times below in America/New_York where noted  
**Report date:** 2026-12-18 (America/New_York)

## Automated results (this agent)

| Suite | Result |
| --- | --- |
| Unit (`NanoFS25Updater.UnitTests`) | **Pass** — 135 tests (Release) |
| Integration (`NanoFS25Updater.IntegrationTests`) | **Pass** — 23 tests (Release) |
| App project build (Release) | **Pass** — 0 warnings / 0 errors |
| Core / Infrastructure builds | **Pass** |
| win-x64 self-contained publish (App + CLI) | **Pass** — portable ZIP built under `artifacts/v1.4.0-preview/` (not committed) |
| Inno Setup installer | **Not run** — ISCC unavailable in this Linux environment |

Representative new coverage: profile ordering/migration, switch preview, shared cache, mod library/collections, storage overview, server history, sync schedule gates, notification center, navigation/page smoke, startup safety / version pin (including BitmapCache absence).

Portable preview SHA-256 (local agent build, unsigned): see `artifacts/v1.4.0-preview/SHA256SUMS.txt` on the build machine. Production installer still requires Windows + Inno Setup via `scripts/Release.ps1`.

## Security pass (code review + guards)

| Area | Status | Notes |
| --- | --- | --- |
| DPAPI feed codes | OK | Still per-profile; exports omit secrets |
| ZIP / path safety | OK | Shared cache uses `FileSafety` + SHA-256 re-verify |
| ReleaseTrust | OK | Unchanged RSA-PSS/SHA-256 update path |
| Holiday overlay | OK | Source tests assert no `new BitmapCache` |
| Auto-sync | OK | Additional schedule/maintenance/game/disk gates |
| History / notifications | OK | Local JSONL only; no network exfiltration |

No new high-severity findings in this pass. HTTP feed trust limitations remain as documented in `SECURITY.md`.

## Performance

| Item | Result |
| --- | --- |
| Startup waits on network before first paint | Not introduced — async init after show preserved |
| Unit suite wall time | ~1–2 s |
| Integration suite wall time | ~3–4 s |
| Windows cold start / UI FPS / large mods folder | **Not measured** (no Windows desktop host) |

## Windows visual & upgrade matrix

| Check | Status |
| --- | --- |
| Fresh install UI walkthrough | **Gap** — requires Windows desktop |
| Upgrade 1.2.3 → 1.3.1 → 1.4.0 | **Gap** — requires Windows desktop |
| Holiday lights + dark/light themes | **Gap** — source guards only |
| UI Automation smoke | **Gap** — no Windows UI Automation host here |

**Release gate:** human Windows verification remains required before production publish.

## Manual checklist (for desktop verifier)

1. Fresh start: shell renders immediately; Activity log shows startup milestones; no black client area with holiday lights on in December.
2. Add two server profiles; favorite/reorder/group; switch and confirm switch preview banner; confirm mods folder unchanged without explicit edit.
3. Check → Preview sync → Sync; confirm shared cache stats rise on Mod Library / Storage.
4. Create a collection; capture library; export/import.
5. Confirm Server history windows and Dashboard checklist update after checks.
6. Set daily/weekly schedule + maintenance window; confirm auto-sync does not run outside window / while game running.
7. Notifications page receives sync/preview entries; tray optional still works when enabled.
