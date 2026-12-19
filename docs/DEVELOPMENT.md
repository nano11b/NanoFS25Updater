# Development and testing

Prerequisites are the .NET 10 SDK, Windows PowerShell or PowerShell 7, and Inno Setup 6 or 7 for packaging. Use an x64 Windows machine with a supported build. WPF development and shell integration require Windows.

On Linux, compile the desktop project and run the unit and integration suites with the commands in the README. The WPF window, tray, registry discovery, and installer cannot be exercised there. GitHub Actions runs the Linux compile-and-test job and the Windows solution build and test job.

```powershell
dotnet restore NanoFS25Updater.slnx
./scripts/Build.ps1
dotnet run --project src/NanoFS25Updater.App
dotnet run --project src/NanoFS25Updater.Cli -- detect --json
```

Use an isolated app-data path when testing changes locally:

```powershell
$env:NANOFS25_DATA = Join-Path $PWD 'artifacts/local-test-state'
```

xUnit tests use generated ZIPs, a checked-in synthetic server XML example shaped like the observed feed, fake HTTP endpoints and temporary directories. The integration suite checks individual and pack transfers, malicious paths, response failures, range behavior, manifest changes, recovery, file-lock failure, and ZIP preservation. Unit tests also cover automation authorization, scheduler catch-up, health findings, sync planning, integrity scans, notification policy, settings migration, and startup source guards.

CLI 2.0.0 adds `inspect`, `logs`, `compare`, `recovery`, and `compatibility` beside the 1.6.0 community commands and the existing detect/status/check/sync/verify/launch/diagnostics commands. Use `--json` for machine-readable output. Exit codes remain 0 success/ready, 2 incomplete or offline, 1 operational failure, 64 usage, and 130 cancellation. File-changing CLI work still uses the same synchronization engine and safeguards as the desktop app.

A bounded live check is available via the CLI's `live-check` command. Supply the feed code through the local Windows credential or process environment. This command reads the statistics XML and public /mods.html. Add `--sample FS25_InGameDashboard.zip` to verify one publicly listed active ZIP, subject to a 1 MiB response limit. It does not invoke the pack endpoint. Development endpoint probes used only read-only requests and sampled small individual archives.

To check narrow layouts, switch Windows display scaling and review setup, the Settings form, keyboard focus and data-grid scrolling. Network drives, alternate storefronts, tray behavior on your desktop, and an in-game join should be validated as part of deployment QA.

