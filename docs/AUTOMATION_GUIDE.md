# Automation guide (1.5.0)

Automation in NanoFS25Updater is local, rule-based, and opt-in. Rules never run shell commands or scripts. File-changing actions stay blocked until you grant the matching permission on the **Automation** page.

## Rules

Each rule has a name, trigger, optional conditions, one action, and an enabled flag. New rules are saved **disabled**. Use **Test** to evaluate a rule without performing its action.

### Triggers

- Application startup
- Server becoming available
- Server manifest changing
- New mods becoming available
- Scheduled maintenance windows
- Internet connectivity restored
- Farming Simulator 25 closing
- Failed downloads becoming eligible for retry
- Application updates becoming available

### Conditions

Selected profile, server availability, game closed, free disk space, pending download size, network type, time of day, day of week, synchronization status, and notification preference.

### Actions

Check server status, refresh the manifest, verify local archives, prepare a synchronization preview, synchronize authorized profiles, retry failed transfers, perform authorized cache maintenance, send notifications, and generate a local activity report.

## Permissions

| Permission | What it unlocks |
| --- | --- |
| Allow automation to change mod files | File-changing actions in general |
| Allow scheduled synchronization | `synchronize-authorized` |
| Allow cache cleanup actions | Cache maintenance (the Storage page still previews before delete) |
| Allow retry of failed transfers | Retry action |

Synchronization still requires a live server check, a closed game, a writable mods folder, and the existing GIANTS / SHA-256 verification path.

## Loop and conflict protection

- A rule cannot re-enter while it is already running.
- File-changing jobs share one exclusive coordinator with verification, cache, and repair work.
- Successful rules cool down for 45 seconds. Failures back off for 10 minutes.
- Three consecutive failures disable the rule until you re-enable it.

## Scheduler

The **Scheduler** page stores daily, weekly, or custom jobs. Jobs run only while the desktop app is open. The updater does **not** install Windows scheduled tasks, wake the computer, or enable startup without your existing Settings choice.

Quiet hours can skip non-health jobs. After sleep, restart, or a missed window, a job may catch up **once**. A second missed cycle is skipped rather than replayed in a loop.

## Presets

Settings → General offers Manual, Balanced, Automated, and Custom. Applying a preset shows a preview. Automated mode does **not** turn on automatic synchronization by itself.

## CLI

`nanofs25updater jobs --json` lists scheduled jobs and automation rules. Existing `sync` still uses the same engine and safeguards as the desktop app.
