# NanoFS25Updater 1.3.0 overhaul roadmap

**Branch:** `cursor/v1.3.0-overhaul-81f1` (Cloud Agent naming; equivalent intent to `feature/v1.3.0-overhaul`)  
**Baseline commit:** `f265ec1` (1.2.3 on `main`)  
**Baseline date:** 2026-12-18 14:41 America/New_York  

## Baseline build and tests

| Check | Result |
| --- | --- |
| `dotnet build NanoFS25Updater.slnx -c Release` | Succeeded, 0 warnings, 0 errors (~9.7s) |
| Unit tests | **74 passed**, 0 failed |
| Integration tests | **19 passed**, 0 failed |
| Approximate App+Core+Infra+tests source | ~7,010 lines of `.cs`/`.xaml` under `src/` and `tests/` |

Largest concentration of complexity today:

| Area | Primary files | Lines (approx.) |
| --- | --- | --- |
| Shell / pages / styles | `Pages.xaml`, `Styles.xaml`, `MainWindow.xaml` | ~1,030 |
| Single WPF view-model | `MainViewModel.cs` + `Configuration.cs` + `Operations.cs` | ~1,746 |
| Sync engine | `Synchronization.cs`, `Transfers.cs`, `Inventory.cs` | ~795 |
| Game / state / updates | `GameDiscovery.cs`, `AppState.cs`, `ApplicationUpdates.cs` | ~660 |

## What already works (preserve)

- Modular Core / ServerProviders / Infrastructure / App / CLI split
- Crash-safe install pipeline (stage → hash → backup → journal → move → verify)
- GIANTS archive hash: `MD5(ZIP bytes ‖ UTF-8 filename stem)` — must not change
- SHA-256 for local integrity, staging, backups, and app updates
- Impulse101 community HTTPS feed gating (exact default profile identity)
- Embedded `ReleaseTrust` public key + `https://updates.seven-labs.com` defaults
- DPAPI feed-code storage; sanitized diagnostics
- CollectionViewSource field roots that fixed the 1.2.1/1.2.2 startup NRE
- Process-wide unhandled exception reporting
- December-only holiday lights overlay
- Style declaration order that fixed the 1.1.1 Settings crash
- CLI sharing the same synchronizer

## Audit summary — critical findings

### Stability and correctness (priority 0–1)

1. **Individual download failure → full pack fallback** (`Synchronization.cs`). One failed ZIP can trigger a multi-gigabyte pack download without a typed per-item error or user confirmation.
2. **Persistent HTTP 5xx never hits offline cache.** `ServerHttp.ReadAsync` converts lasting 5xx to `UpdaterException`; the UI offline fallback only catches `IOException`.
3. **Pause is cancel-and-restart.** Partial `.part` progress is only useful when the origin honours Range + strong ETag; Impulse historically did not.
4. **Lock vs state keying mismatch.** Mods-folder lock is shared, but journals/receipts are per profile+origin. Two profiles on one mods folder cannot recover each other’s crashes; “Archive unrelated” can harm the other profile’s mods.
5. **Single-server settings model.** `AppSettings.Server` has no schema version and no profile list — blocks multi-profile without a migration story.
6. **`NANOFS25_FEED_CODE` applies to every profile.** Multi-profile would leak the env-provisioned code to arbitrary origins unless scoped.
7. **`ProfileEditor` keeps a single `.nano-backup`.** A second mods-directory switch destroys the user’s original override backup.

### Performance

8. Roughly **ten read/hash passes per installed mod** (inspect, stage, old file, backup, post-move, final rescan).
9. Serial inventory scan with no progress; CRC is a managed byte loop.
10. Bandwidth limit is split statically per concurrent slot; speed is a cumulative average (poor ETA).
11. Activity log does synchronous directory sort on every write from download workers.
12. Holiday lights rebuild all bulbs on every resize.

### UI / UX

13. One 1.7k-line view-model; pages are string-keyed `DataTemplate`s with heavy duplication.
14. Header status colours are fixed per slot, not per state (e.g. sync failure can look “success green”).
15. Empty states fire before first check (“No mods match this filter”).
16. Busy operations leave buttons enabled; clicks silently no-op.
17. Downloads page lacks per-row progress, pending/failed queues, and empty states.
18. Settings “categories” are visibility toggles on one long page — not the 1.3.0 category model.
19. No multi-profile UI; the word “Profile” means FS25 user-data folder today.
20. **Direct “Join Server” launch is not supported by FS25** (no documented client connect-by-IP/name args). Closest UX: rename action, copy live server name to clipboard, guide Multiplayer → Join Game.

### Testing gaps

21. No App/XAML project reference from tests — style/order and CollectionViewSource are text-guarded only.
22. Missing golden GIANTS-hash vector, settings schema migration fixtures, multi-profile isolation tests, pack-fallback policy tests, update-channel UX tests.

## Non-goals and hard constraints

- Do not weaken TLS validation, redirect policy, or release signature checks
- Do not embed private signing keys or deploy the production update Worker without explicit approval
- Do not silently delete personal mods or overwrite without backup + confirmation
- Do not fabricate server stats or placeholder UI that looks live when data is stale
- Do not modify game binaries or bypass platform DLC entitlement
- Preserve 1.2.x settings and Impulse101 defaults through migration
- Keep holiday lights December-gated and non-blocking

## Target product shape (1.3.0)

| Area | Outcome |
| --- | --- |
| Visual | Cohesive dark-first agriculture-inspired theme; refined light/system; consistent tokens, spacing, density |
| Dashboard | Single readiness state machine + checklist; clear primary action; never present stale feed as live |
| Mod Manager | Virtualized grid, attention filter, multi-select actions, detail panel, reverify/redownload/restore |
| Downloads | Queued / active / failed / history; speed + ETA; safer pack fallback confirmation |
| Profiles | Multiple server profiles with import/export (no secrets), explicit mods-dir switches |
| Server page | Latency, stale markers, optional aggregate history without player PII |
| Launch | Better detection messaging; “Join Server” = launch + clipboard server name (no fake direct-connect) |
| Settings | Category IA matching section 14 of the overhaul brief |
| Updates | Richer notes/progress UX on the existing Seven Labs contract |
| Quality | Expanded tests; measured startup/scan/sync notes; full docs + release prep |

## Phased implementation plan

### Phase 1 — Audit and roadmap (this document)

- [x] Repository inspection and architecture review
- [x] Baseline build/test capture
- [x] Roadmap published as `docs/OVERHAUL_1.3.0.md`

### Phase 2 — Stability and architecture foundations

Priority order:

1. [x] **Settings schema version + migration harness** (`SchemaVersion`, normalize/migrate from 1.2.x)
2. [x] **Typed readiness model** (`ReadinessState` / `StatusTone` + tone-coloured shell badges)
3. [x] **Sync failure policy** — per-item failure recording; desktop confirms before pack fallback (`PackFallbackMode.Confirm`)
4. [x] **Offline fallback for persistent 5xx** (final transient failure throws `IOException`)
5. [x] **Feed-code scoping** — global `NANOFS25_FEED_CODE` only for Impulse101; others use `NANOFS25_FEED_CODE_<id>`
6. [x] **Profile store sketch** — `Profiles[]` + `ActiveProfileId` with Impulse101 as default; legacy single-`Server` migration
7. [x] **Golden regression tests** — GIANTS hash vector, readiness tones, schema migration (CollectionViewSource/style/ReleaseTrust guards retained)
8. [ ] Begin splitting view-model concerns behind stable public commands (incremental, keep CLI untouched)

Exit criteria: all existing tests green; new foundation tests green; no behaviour regressions for Impulse101 single-profile users. **Met for items 1–7** (79 unit + 19 integration passing after Phase 2).

### Phase 3 — Download and synchronization engine

1. [ ] Transfer job state machine + persisted queue metadata
2. [x] Resume key = URL + server hash + expected size (not whole-manifest fingerprint)
3. [x] Range capability probe; drain messaging when ranges unsupported (partials discarded on 200-after-Range)
4. [x] Global token-bucket bandwidth (`BandwidthGate`) shared across concurrent downloads
5. [x] EWMA speed + aggregate ETA (size discovery when feed omits size still open)
6. [ ] Reduce redundant hashing (reuse candidate SHA-256; seed hash cache)
7. [x] Faster ZIP CRC via `System.IO.Hashing.Crc32` + inventory scan progress callback
8. [x] Activity log batched/deferred writes

Exit criteria: integration tests cover retry, cancel, interrupted install recovery, pack-fallback gate; no integrity shortcut. **Partially met** — bandwidth/range/activity landed; persisted queue still open.

### Phase 4 — UI redesign foundation

1. [x] Named theme token map (agriculture dark + light + system) with semantic success/warning/error/info brushes
2. [x] Shell header badges (state-coloured) + dashboard readiness summary
3. [ ] Control templates: buttons, inputs, DataGrid, scrollbars, tooltips, dialogs
4. [ ] Responsive sidebar + wrap behaviour; DPI-safe text (no clipped primary actions)
5. [x] Preserve holiday lights (hit-test none, December gate) — already present; keep through redesign

Exit criteria: visual language applied across all pages without functional regressions; style-order tests updated carefully.

### Phase 5 — Dashboard, Mod Manager, Server, Profiles

1. [x] Dashboard readiness summary + primary CTAs (sync/check/join/open mods)
2. [x] Mod Manager: attention filter, detail explanations (multi-select/context still open)
3. [x] Downloads page: active / pending / failed / completed queues + progress
4. [x] Server monitoring: latency, freshness/stale markers, recent connection history
5. [x] Multi-profile switch/duplicate/import/export UI
6. [x] Launch → **Join Server** label + clipboard helper

### Phase 6 — Settings, notifications, backups, diagnostics

1. [x] Settings IA (General, Appearance, FS25, Server Profiles, Downloads, Sync, Backups, Notifications, App Updates, Advanced, Diagnostics)
2. [x] Notification dedupe (10-minute window); preference toggle retained
3. [x] Opt-in backup retention + integrity verify/display (multi-select restore still open)
4. [x] Diagnostics category + sanitized export entry point
5. [ ] Tray/single-instance activation when already running

### Phase 7 — Security and performance pass

1. [x] Path/ZIP/XML/TLS review confirmed (DTD off, no cert bypass, Range drain, DPAPI scoping) — see `docs/SECURITY.md`
2. [x] Parallel inventory inspect (1–4 workers); holiday lights resize debounce (BitmapCache removed in 1.3.1 — caused black client area)
3. [x] Update Worker contract unchanged (no production deploy)
4. [x] HTTP feed trust limits documented in SECURITY + in-product transport label
5. [~] Measurable notes (automated suite timings below; Windows cold-start still manual)

**Measured on this agent (Release, Linux CI-equivalent):** unit suite ~1–2s (95 tests), integration ~3s (19 tests), App build ~2s. Inventory parallelism and bandwidth gate land in 1.3.0; full Windows cold-start / 100+ mod scan timings remain a desktop checklist item.

### Phase 8 — Testing

Expand unit + integration coverage for: settings migration, multi-profile isolation, pack policy, 5xx offline cache, update verify, readiness mapping, inventory force-verify, game-running guard, backup restore matrix. Add Windows desktop checklist (manual) for DPI/themes/window sizes.

**Progress:** schema/profile migration, readiness, GIANTS hash, TransferKeys, BandwidthGate, RangeCapability, ProfileImport, ServerFreshness, CollectionViewSource/style/ReleaseTrust guards covered. Remaining: deeper multi-profile isolation + pack-policy + backup prune matrix.

### Phase 9 — Documentation and release prep

- [x] README, USER_GUIDE, SECURITY, SYNCHRONIZATION, CHANGELOG updates
- [x] `docs/DEVELOPMENT_REPORT_1.3.0.md`
- [x] `Directory.Build.props` → **1.3.0**
- [ ] Build installer/portable/SHA256SUMS on Windows release host
- [ ] Publish GitHub release / update-server KV **only with explicit approval**

## Suggested PR / commit cadence

Prefer stacked, reviewable commits on `cursor/v1.3.0-overhaul-81f1`:

1. Roadmap + baseline notes
2. Schema/readiness/sync-policy foundations
3. Engine scheduler/resume
4. Theme + shell
5. Feature pages (dashboard/mods/downloads/profiles)
6. Settings/notifications/backups
7. Tests + docs + version bump

Open or update one long-lived PR; keep CI green after each major phase.

## Immediate next actions

1. Implement Phase 2 foundations in code with regression tests
2. Keep Impulse101 defaults and update-server trust path untouched
3. Treat “Join Server” as launch + clipboard (document FS25 limitation in USER_GUIDE)
