# Architecture review — 2.0.0

## Current modules

| Project | Responsibility |
| --- | --- |
| Core | Inventory, synchronization, automation, community contracts, and the new compatibility, inspector, log, comparison, recovery, storage-preview, and safe-mode services |
| ServerProviders | GIANTS / Impulse public feed provider |
| Infrastructure | Windows discovery, JSON stores, DPAPI Discord credentials, update client |
| App | WPF shell and partial view-models |
| CLI | Same services as the desktop app |

No new projects were added. WPF is retained. MainViewModel gained a `CompanionCommands` partial instead of more Dashboard code.

## Boundaries kept

- Community HTTP, Discord, and log analysis stay outside the synchronization engine.
- Inspectors and analyzers never execute Lua or rewrite archives.
- ReleaseTrust RSA-PSS, GIANTS hash, SHA-256, and DPAPI are unchanged.
- Safe mode is process-local and does not rewrite settings.

## Not split further

A plugin loader, SQLite store, or hosted directory would add trust and migration risk without a documented service to connect to. Those stay deferred.

## Known gaps

Windows GUI rendering, tray, high-DPI, and installer visual upgrade remain unverified on this Linux agent. Performance baselines that require a Windows desktop were not invented.
