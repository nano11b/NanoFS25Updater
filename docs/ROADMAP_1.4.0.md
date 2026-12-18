# NanoFS25Updater 1.4.0 — Advanced Server Management & Intelligence

**Release name:** Advanced Server Management & Intelligence Update  
**Branch:** `feature/v1.4.0-server-intelligence`  
**Trackers:** NU-19 (merged #15), NU-20 (merged #16), NU-21 (QA + release prep)  
**Baseline:** `main` @ 1.3.1 (`516184e` — black-screen hotfix shipped)  
**Constraint:** Preserve 1.3.x UI/branding; no full rewrite; **no release/update-server publish** until Sam authorizes.

---

## Phase 1 — Baseline status (completed this audit)

| Check | Result |
|-------|--------|
| Version on `main` | **1.3.1** (`Directory.Build.props`) |
| Black-screen / `BitmapCache` | **Resolved** — no `CacheMode`/`new BitmapCache` in overlay; transparent background; startup milestones + ContentRendered check (`docs/STARTUP_REGRESSION_REPORT.md`) |
| Debug App build | Pass (0 warnings) |
| Release App build | Pass (0 warnings) |
| Unit tests | **98** passed |
| Integration tests | **23** passed |
| Windows GUI visual verify | **Not available** in this Linux agent environment — remains a release gate |
| Startup / sync / memory baselines | Not measured on Windows desktop yet; record during Phase 6 on a Windows host |

**Critical regressions from 1.3.x:** none open after 1.3.1. Proceed with feature work.

---

## Existing vs 1.4.0 gaps (inventory)

Legend: **Have** = usable today · **Partial** = foundation only · **Missing** = new work

### Multi-server profiles
| Capability | Status | Notes |
|------------|--------|-------|
| Multiple profiles in settings | **Have** | `AppSettings.Profiles` + schema v1 migration |
| Switch / duplicate / import / export (non-secret) | **Have** | `ServerProfileCommands.cs` |
| Per-profile mods directory override | **Have** | `ServerProfile.ModsDirectory` |
| Per-profile refresh intervals | **Have** | Stats/Map/Manifest seconds on profile |
| DPAPI feed codes per profile | **Have** | Scoped credential paths |
| Impulse101 default for new installs | **Have** | Default `ServerProfile` |
| Add / edit / rename / remove without wiping mods | **Partial** | Duplicate/export/import exist; no dedicated create/edit/delete UX beyond Settings |
| Favorites, reorder, groups, icons, recent | **Missing** | Model + UI |
| Dedicated Servers browser page | **Missing** | Only single-server “Server” page |
| Independent download/notif/backup prefs per server | **Partial** | Mostly global settings |

### Intelligent switching & preview
| Capability | Status | Notes |
|------------|--------|-------|
| Profile switch + clear plan | **Have** | Reload settings; user must re-check |
| Sync preview / dry-run (desktop) | **Missing** | CLI has `--dry-run` |
| gameSettings.xml switch with backup + approval | **Missing** | High-risk; careful design |
| Cross-profile archive reuse analysis | **Partial** | Sync compares one mods dir |

### Mod intelligence
| Capability | Status | Notes |
|------------|--------|-------|
| Mod Manager + filters + status | **Have** | `ModComparison` / `ModStatus` |
| GIANTS hash + SHA-256 | **Have** | Must preserve |
| Dependencies field on remote mods | **Partial** | Model has `Dependencies`; limited UI |
| Global Mod Library page | **Missing** | |
| Named mod collection profiles | **Missing** | Distinct from server profiles |
| Shared content-addressed cache | **Partial** | Download cache under profile sync paths; not CAS library |
| Storage management page | **Partial** | Settings chips only |

### Server intelligence
| Capability | Status | Notes |
|------------|--------|-------|
| Latency / freshness / connection history | **Have** | Dashboard + Server page |
| Historical metrics / charts (24h/7d/30d) | **Missing** | Needs retention store |
| Manifest change intelligence UI | **Partial** | Change summary on check; no history UI |
| Actionable readiness checklist | **Partial** | Single readiness label/tones |

### Automation & UX
| Capability | Status | Notes |
|------------|--------|-------|
| Auto-check / auto-sync | **Have** | Global; default auto-check on |
| Per-server schedules / maintenance windows | **Missing** | |
| Notification center + history | **Partial** | Tray + banners + dedupe; no in-app center |
| Download queues (active/pending/failed/completed) | **Have** | Enhance multi-server / cache stats |
| Nav groups (Overview / Mods / Management) | **Missing** | Flat nav today |
| Local statistics page | **Missing** | No telemetry (keep local-only) |
| SQLite | **Missing** | Evaluate in Phase 4; only if JSON history is insufficient |

### CLI
| Capability | Status | Notes |
|------------|--------|-------|
| check / sync / verify / `--dry-run` / `--json` | **Have** | Extend for profiles/cache/status |

### Startup safety (must not regress)
| Guard | Status |
|-------|--------|
| No BitmapCache on holiday overlay | **Have** (1.3.1) |
| CollectionViewSource rooted | **Have** (1.2.2+) |
| Startup milestone logging | **Have** |
| ContentRendered shell check | **Have** |
| UI must render without network | **Have** (async init after show) |

---

## Implementation principles

1. **Extend, don’t rewrite** — grow Core/Infrastructure APIs; keep WPF presentation thin.
2. **Ship vertical slices** — each phase leaves the app buildable and testable.
3. **Prefer safe copies over hard links** for shared cache unless thoroughly tested.
4. **Defer unreliable claims** (full Lua conflict detection, “true uptime”) rather than fake UI.
5. **No secrets in repo**; no production update-server publish without authorization.
6. **Windows visual verification** is a hard release gate — document when unavailable.

---

## Phase plan

### Phase 2 — Advanced server management
**Goal:** First-class multi-server UX without breaking Impulse101 defaults.

1. Extend `ServerProfile` / settings: `Favorite`, `Group`, `SortOrder`, `IconKey`, `LastAccessedAt`, optional per-profile download/notification overrides (nullable → inherit global).
2. Commands: add, edit, rename, remove (mods untouched), set default, reorder, favorite.
3. New **Servers** page (list + optional compact cards): status from cache, search/filter/sort; polite multi-server refresh (staggered, stale labels).
4. Switching workflow: fetch manifest → compare → size estimate → preview dialog → sync; explain mods-dir / gameSettings changes with backup + confirm.
5. Migration: preserve `ActiveProfileId`; never overwrite user default on upgrade.
6. Tests: profile CRUD, migration, switch isolation, import validation.

**Defer if needed:** custom icon uploads (ship keyed icons first); unlimited polling of all servers.

### Phase 3 — Intelligent mod management
1. **Mod Library** page: index known archives (server remotes + local), search/filter, integrity, associations.
2. Safe modDesc.xml metadata read (no script execution).
3. Mod collection profiles (named inventories / directories) with export/import.
4. Compatibility overview panel (confirmed vs warning).
5. Shared cache: SHA-256 content-addressed store under app data; validate before reuse; refcounts; copy into profile mods dirs.
6. **Storage** page: active / cache / backups / temp / recoverable estimate + cleanup previews.

**Defer if needed:** hard links; automatic personal-mod deletion.

### Phase 4 — Server intelligence
1. Lightweight history store (start with JSONL/SQLite decision after spike).
2. Metrics: online/offline observations, latency, players, map/version/manifest fingerprints — mark gaps when app was not running.
3. Charts for 24h / 7d / 30d with honest labels (not in-game ping / not guaranteed uptime).
4. Server Changes UI from successive fingerprints.
5. Dashboard readiness checklist with Verified/Warning/Failed/Unknown + actions.

### Phase 5 — Automation & usability
1. Scheduled sync (opt-in): daily/weekly/maintenance hours; game-running + disk + overlap guards.
2. In-app notification center + preferences; keep tray optional.
3. Download manager: prioritization, per-file errors, cache-reuse stats, multi-profile queue clarity.
4. Desktop sync preview / dry-run (parity with CLI).
5. Nav grouping + empty/loading/error polish; keep themes + holiday lights.

### Phase 6 — Quality assurance
1. Security pass (DPAPI, ZIP, paths, update trust).
2. Performance: startup must not wait on network/hash; measure when Windows host available.
3. Expand unit/integration tests per §26 of the brief.
4. Windows visual + upgrade matrix (1.2.3 → 1.3.1 → 1.4.0); screenshots.
5. UI Automation smoke if Windows host exists — else explicit gap in TEST_REPORT.

### Phase 7 — Release preparation
1. Bump to **1.4.0**; CHANGELOG; USER_GUIDE / SECURITY / SYNCHRONIZATION / CLI docs.
2. `DEVELOPMENT_REPORT_1.4.0.md`, `TEST_REPORT_1.4.0.md`, `RELEASE_NOTES_1.4.0.md`.
3. Build installer + portable + SHA256SUMS; validate locally.
4. **Stop** — publish only with explicit approval.

---

## Progress checklist

- [x] Phase 1 audit + this roadmap
- [x] Phase 2 server management — model + CRUD + reorder + Group/IconKey + Servers browser (cached status) + switch preview banner (**gameSettings.xml auto-edit** and **per-profile download/notif overrides** deferred)
- [x] Phase 3 mod library / cache / storage — Mod Library, shared CAS, collections/compat, Storage page (cleanup preview only; hard links deferred)
- [x] Phase 4 monitoring / changes / readiness — JSONL history + 24h/7d/30d text summaries + changes UI + dashboard checklist (no fake chart library; honesty labels)
- [x] Phase 5 automation / notifications / UI — schedule gates, notification center, dry-run, nav groups, cache-reuse notes
- [x] Phase 6 QA + Windows visual — automated tests + security pass; Windows GUI matrix documented as gap in `TEST_REPORT_1.4.0.md`
- [x] Phase 7 docs + packages — version 1.4.0 + changelog/guides/reports + portable win-x64 ZIP validated locally; Inno installer needs Windows; **no GitHub/update-server publish**

---

## Risks

| Risk | Mitigation |
|------|------------|
| Scope explosion | Defer non-critical items with notes; ship solid Phase 2–3 first |
| Shared mods dir races | Job locks; refuse overlapping syncs |
| gameSettings.xml edits | Explicit consent + backup; never silent |
| SQLite complexity | Spike; keep JSON if history volume is low |
| Startup black screen regress | Keep 1.3.1 guards; source tests; no BitmapCache on overlays |
| No Windows GUI here | Document; require human/desktop verification before ship |

---

## Next action

**Stop for release gate:** Windows visual verification + Sam’s explicit publish authorization. Tracker: NU-21.
