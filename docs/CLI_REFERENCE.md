# CLI reference

`nanofs25updater` uses the same services as the desktop app.

## Existing commands

`detect`, `status`, `check`, `sync`, `verify`, `launch`, `diagnostics`, `server`, `live-check`, `profiles`, `readiness`, `health`, `jobs`, `cache-stats`, `activity`, `communities`, `announcements`, `events`

## 2.0.0 commands

| Command | Purpose | Required options |
| --- | --- | --- |
| `inspect` | Read-only ZIP inspection | `--archive FILE.zip` |
| `logs` | Analyze an FS25 log | `--log FILE` or a detected profile log |
| `compare` | Compare two cached server snapshots | `--left` and `--right` profile id or name |
| `recovery` | Recovery Center status | Active mods folder when available |
| `compatibility` | Static inventory compatibility | Active mods folder |

`--json` writes structured output. `--output` can save a sanitized log report. `--safe-mode` is accepted and does not change CLI file-safety rules.

Exit codes: 0 success, 2 incomplete or attention needed, 1 operational failure, 64 usage, 130 cancelled.

File-changing work still requires the same authorization as earlier versions. `sync` remains the only command that installs archives.
