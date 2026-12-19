# NanoFS25Updater 1.5.0 — Intelligent Automation & Reliability

**Release name:** Intelligent Automation & Reliability Update  
**Branch:** `feature/v1.5.0-intelligent-automation`  
**Baseline:** `main` @ 1.4.0 (`aa7f283` — Prepare 1.4.0 release)  
**Constraint:** Preserve 1.3.x / 1.4.0 UI, branding, Impulse101 defaults, GIANTS hashes, and Seven Labs update trust. **No merge, no GitHub release, and no production update-server change** until Sam authorizes a ship.

---

## Phase 1 — Baseline status

| Check | Result |
|-------|--------|
| Version on `main` | **1.4.0** (`Directory.Build.props`) |
| Open GitHub issues | **None** (only closed PRs #1–#17) |
| Black-screen / `BitmapCache` | **Resolved** in 1.3.1; source tests still assert no `BitmapCache` |
| Debug App + CLI builds (Linux, EnableWindowsTargeting) | **Pass** — 0 warnings |
| Release App + CLI builds | **Pass** — 0 warnings |
| Unit tests | **138** passed (Release) |
| Integration tests | **23** passed (Release) |
| Windows GUI visual verify | **Not available** in this Linux agent environment — remains a release gate |
| Startup / sync / memory baselines on Windows desktop | Not measured here; CLI compile times used as a Linux proxy only |

**Critical 1.4.0 regressions:** none found in automated Linux builds/tests. Proceed with feature work. If a later phase introduces a compile or test regression, stop and fix it before continuing.

README currently still says 1.3.0 in places; 1.5.0 documentation updates will correct that.

---

## Existing 1.4.0 foundations to extend (not duplicate)

| Area | Have in 1.4.0 | 1.5.0 work |
|------|----------------|------------|
| Auto-check / auto-sync | Interval + daily/weekly + maintenance hours | Rule engine, job coordinator, missed-schedule handling |
| Notifications | In-app JSONL center + 10-minute in-memory dedupe | Categories, quiet hours, grouping, navigation targets, provider interface |
| Sync preview | Desktop dry-run + CLI `--dry-run` | Full planner: reuse / download / backup / leave untouched |
| Shared cache | SHA-256 CAS verify-before-reuse | Storage analytics, retention preview, cleanup revalidation |
| Server history | JSONL 24h/7d/30d honesty labels | Adaptive polling, availability history, change timeline (keep honesty labels) |
| Storage page | Usage buckets + cleanup **preview only** | Cache hit stats, duplicate detection, authorized cleanup that revalidates targets |
| CLI | detect/status/check/sync/verify/launch/diagnostics | profiles, readiness, health, jobs, cache-stats, JSON, documented exit codes |
| Settings schema | v2 (profiles + favorites) | v3 migration with recoverable `settings.json` backup |
| Startup guards | ContentRendered check, rooted CollectionViewSource, no BitmapCache | Keep all guards; smoke tests for new pages |

---

## Implementation principles

1. **Extend, don’t rewrite.** Grow Core services; keep WPF presentation thin.
2. **No fabricated stats.** Dashboard recommendations, health, and analytics come from real local state.
3. **Authorization first.** File-changing automation, scheduled sync, and cache cleanup require explicit user consent. Rules cannot run shell commands.
4. **Safety preserved.** GIANTS hash + SHA-256, ZIP/path/reparse guards, DPAPI, ReleaseTrust RSA-PSS/SHA-256, no ZIP recompression.
5. **Honest limits.** Availability is not guaranteed uptime; feed latency is not in-game ping; Windows GUI testing is a release gate when unavailable.
6. **Ship stability over feature count.** If a phase regresses builds or tests, fix before continuing.

---

## Phase plan

### Phase 2 — Automation foundation
- `JobCoordinator` with exclusive job groups (sync, verify, cache, repair).
- Rule engine: triggers, conditions, bounded actions, cooldown, loop prevention, failure backoff.
- `MaintenanceScheduler` for daily/weekly/custom jobs, quiet hours, DST-safe local clock, at most one missed-job catch-up.
- Execution history JSONL.
- Automation page (create/enable/disable/test rules). No arbitrary scripts.

### Phase 3 — Synchronization intelligence
- `SyncPlanner` from current `SyncPlan` + shared cache + disk + game-running state.
- Adaptive concurrency within configured 1–6 limits; adaptive retry delays; bounded retries.
- Integrity monitor: metadata cache as optimization, complete scan option, notify + repair options.
- Manifest change history: added/removed/version/checksum/map/game version; no invented changelogs.
- Storage analytics and safe cleanup preview + revalidation. Individual ZIP strategy and pack fallback retained.

### Phase 4 — Diagnostics and recovery
- Health Center statuses: Healthy / Warning / Requires Attention / Critical / Unknown.
- Safe repairs: revalidate directory, rebuild inventory index, refresh metadata, reverify cache, retry failed transfers, recover interrupted transactions, restore defaults **with approval**.
- Recovery point before potentially destructive repairs. Never auto-delete personal mods, backups, or savegames.
- Keep 1.3.1 startup safeguards; UI still renders without network.

### Phase 5 — Player experience
- Smart launcher modes: Launch Game, Check and Launch, Synchronize and Launch, Prepare Selected Server, Launch Without Server Checks. Bypass optional checks only with visible warnings. No platform auth/DLC bypass. No fake direct-join claim.
- Dashboard recommended actions from live state.
- Notification policy: categories, quiet hours, unread counts, page navigation.
- Configuration presets: Manual / Balanced / Automated / Custom with preview; automation never activates without approval.
- Navigation groups: Overview / Mods / Automation / Management / Application.

### Phase 6 — Performance, security, migration
- Local-only analytics (startup, latency, sync/verify duration, throughput, cache hits). No telemetry.
- Schema v3 migration with settings backup; preserve profiles, credentials, caches, themes, history.
- Background timer: no duplicate workers, cancellation on shutdown, no UI-dispatcher blocking.
- Security review: automation cannot execute commands; update packages still require signature + SHA-256 + user approval.

### Phase 7 — Testing and release preparation
- Unit/integration coverage for new engines.
- Linux compile + tests; Windows GUI / installer remain outstanding if this agent cannot run them.
- Docs: this roadmap, development/test/release notes, automation and recovery guides, README/changelog.
- **Stop.** Do not publish a GitHub release or change https://updates.seven-labs.com.

---

## Risks

| Risk | Mitigation |
|------|------------|
| Scope explosion | Core services first; UI wires real commands; defer only with documented gaps |
| Recursive automation | Cooldown, in-flight lock, max consecutive failures |
| Missed schedules looping | Single catch-up per job, then skip |
| Cleanup deleting live mods | Revalidate targets; never touch active mods, backups, recovery journals, or user archives |
| Startup black screen | Keep 1.3.1 source guards and smoke tests |
| No Windows desktop here | Document; require human GUI verification before ship |

---

## Acceptance (development build, not a published release)

- App and CLI compile; automated tests pass.
- Existing 1.4.0 flows remain: check, preview, sync, backups, profiles, notifications, holiday lights, themes.
- Automation cannot change files without authorization.
- Settings migrate from schema 0–2 without requiring data deletion.
- Windows visual testing, installer, and production publish stay **blocked on Sam’s go-ahead** and a Windows host.

---

## Progress checklist

- [x] Phase 1 audit + this roadmap
- [x] Phase 2 automation / jobs / scheduler
- [x] Phase 3 planner / downloads / integrity / cache
- [x] Phase 4 health / repairs / startup
- [x] Phase 5 launcher / dashboard / notifications / presets / UI
- [x] Phase 6 analytics / migration / reliability / security
- [x] Phase 7 tests, docs, development artifacts (no publish)

Windows GUI testing, Inno Setup, and production publish remain outstanding release gates.
