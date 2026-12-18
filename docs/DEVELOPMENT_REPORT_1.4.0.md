# NanoFS25Updater 1.4.0 development report

**Release name:** Advanced Server Management & Intelligence Update  
**Trackers:** NU-19 / NU-20 / NU-21  
**Baseline:** 1.3.1 (`516184e`)  
**Report date:** 2026-12-18 (America/New_York)

## Summary

Version 1.4.0 extends the 1.3.x desktop updater with first-class multi-server management, mod library intelligence, shared content cache, server history, automation schedules, and usability polish — without rewriting the 1.3.x UI language or removing Impulse101 / GIANTS / release-trust foundations.

## Changes completed

### Phase 2 — Server management
- Profile fields: Favorite, Group, SortOrder, IconKey, LastAccessedAt, DefaultProfileId (schema v2)
- Servers browser with search/filter; inactive rows hydrate from `ManifestStore` cache (no background multi-poll)
- Switch preview after activate (check + banner); `gameSettings.xml` auto-edit deferred
- Reorder, Group/IconKey editors in Settings

### Phase 3 — Mod intelligence
- Mod Library index (local + remote merge, search/filter)
- Shared SHA-256 CAS under `library/objects` with verify-before-reuse and sync integration
- Named mod collections with import/export and compatibility summary
- Storage page with cleanup preview (no automatic deletion)

### Phase 4 — Server intelligence
- JSONL history per profile; 24h/7d/30d text summaries with honesty labels
- Fingerprint change detection UI on Server page
- Dashboard readiness checklist (Verified / Warning / Failed / Unknown style states)

### Phase 5 — Automation & usability
- Sync schedule modes + maintenance windows gated in poll/auto-sync
- In-app notification center (tray remains optional)
- Desktop Preview sync dry-run
- Grouped sidebar navigation

### Deferred (documented)
- Automatic `gameSettings.xml` rewrite on server switch
- Per-profile download/notification overrides
- Live multi-server polling
- Hard links for shared cache
- Chart library for history (text summaries only)

## Performance notes

- Startup still shows the shell before network/hash work; milestones remain logged.
- Shared cache and history I/O are append/read of small JSON/JSONL files; large ZIP copies remain the dominant sync cost.
- **Windows cold-start and large-mod-folder timings were not measured in this Linux agent environment** — see `TEST_REPORT_1.4.0.md`.

## Security notes

See `docs/SECURITY.md` updates and `TEST_REPORT_1.4.0.md` security pass. No intentional weakening of ReleaseTrust, DPAPI scoping, ZIP/path guards, or HTTPS update policy.

## Packaging

Release packaging scripts remain `scripts/Release.ps1` / `scripts/Build.ps1` (Windows + Inno Setup). This agent validated `dotnet` builds/tests and produced an unsigned win-x64 portable ZIP under `artifacts/v1.4.0-preview/` (gitignored). Signed installer artifacts still require a Windows host, Inno Setup, and signing certs.
