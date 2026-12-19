# NanoFS25Updater 1.5.0 development report

**Release name:** Intelligent Automation & Reliability Update  
**Baseline:** 1.4.0 (`aa7f283`)  
**Branch:** `feature/v1.5.0-intelligent-automation`  
**Report date:** 2026-12-19 (America/New_York)  
**Publish status:** Development only. Not merged. No GitHub release. Production `updates.seven-labs.com` unchanged.

## Summary

Version 1.5.0 extends the 1.4.0 desktop updater with a local automation engine, maintenance scheduler, Health Center, sync planner, integrity monitoring, launch preparation, presets, local analytics, schema 3 migration, and CLI inspection commands. Existing synchronization, hash, trust, and startup safeguards were preserved.

## New features

- Automation rules: triggers, conditions, actions, test/enable/disable, execution history, permission flags.
- Job coordinator that serializes conflicting mods-folder work.
- Scheduler with daily/weekly/custom jobs, quiet hours, and single missed-job catch-up.
- Health Center with statuses, findings, and safe repairs.
- Sync planner showing download / reuse / replace / backup / leave.
- Manifest snapshot history and comparison without invented changelogs.
- Adaptive concurrency (opt-in) and bounded adaptive retry delays.
- Integrity scan with complete rehash option.
- Launch modes and pre-launch checks.
- Dashboard recommended actions from real state.
- Configuration presets with preview; Automated does not enable AutoSync.
- Local statistics page and sanitized activity export.
- CLI: `profiles`, `readiness`, `health`, `jobs`, `cache-stats`, `activity`.

## Existing features improved

- Notification center unread counts and page targets.
- Download retries: bounded attempts with adaptive delay.
- Storage page records cache retention days (cleanup remains explicit).
- Navigation grouped into Overview / Mods / Automation / Management / Application.
- Settings migration from schema 0–2 to 3 with a `.bak` copy.

## Bugs fixed

No open 1.4.0 GitHub issues were present. README still advertised 1.3.0; documentation was updated for 1.5.0. No compile or automated-test regressions remained at the end of this run.

## Architecture

New Core services: `JobCoordinator`, `AutomationEngine`, `MaintenanceScheduler`, `HealthCenter`, `SyncPlanner`, `ManifestChangeHistoryStore`, `IntegrityMonitor`, `AdaptiveDownload`, `StorageAnalytics`, `ServerMonitoring`, `NotificationPolicy`, `LocalAnalyticsStore`, `ConfigurationPresets`, `LaunchWorkflow`, `DashboardRecommendations`, `ActivityExport`. App wiring lives in partial view-model files. JSON/JSONL stores stay under app data; SQLite was not introduced.

## Security

- Automation cannot run arbitrary commands.
- File-changing automation and scheduled sync require explicit permission flags.
- Discord remains disabled.
- Update packages still require signature, SHA-256, and user approval.
- GIANTS archive hash and SHA-256 verification unchanged. Original ZIP bytes are not recompressed.

## Performance

See `TEST_REPORT_1.5.0.md`. Windows desktop timings were not measured here. Startup still shows the shell before network work.

## Tests

163 unit tests and 23 integration tests passed on Linux. Windows GUI, installer, and visual upgrade matrix were not executed.

## Known limitations

- Windows visual testing, tray, installer, and high-DPI checks were not run.
- History charts remain text summaries.
- Shared-cache hard links remain unused.
- `gameSettings.xml` is still not rewritten automatically on server switch.
- Cache cleanup from automation notifies and previews; deletion stays a confirmed Storage action.
- Per-server live polling of every profile is still avoided to limit traffic.
- `--authorize-sync` is documented; CLI `sync` behavior is otherwise unchanged.

## Deferred

- Discord provider implementation
- Chart library for history/analytics
- Windows Task Scheduler integration (intentionally omitted)
- Direct multiplayer join (no official tested mechanism)

## Build instructions

Windows: `./scripts/Build.ps1` then `./scripts/Release.ps1` for installer + portable + SHA256SUMS.  
Linux: compile App/CLI and run unit + integration tests as in the README. WPF cannot be launched on this Linux agent.

## Release preparation status

Development artifacts were built locally and not published. Ship only after Sam’s explicit go-ahead and Windows GUI verification.
