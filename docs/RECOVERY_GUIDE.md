# Recovery guide (1.5.0)

Use **Health Center** when setup, downloads, or a previous synchronization left the updater in a bad state.

## Statuses

Healthy, Warning, Requires Attention, Critical, Unknown.

Each finding includes the affected component, probable cause, recommended solution, and a repair action when one is safe.

## Safe repairs

| Action | What it does | What it will not do |
| --- | --- | --- |
| Revalidate directory | Recheck game, profile, and mods folder | Change `gameSettings.xml` |
| Rebuild inventory | Force a fresh local ZIP comparison | Delete personal mods |
| Refresh metadata | Live server check | Install files while offline |
| Reverify cache | Recheck cached archives | Trust unverified bytes |
| Retry transfers | Run synchronization after authorization | Bypass backups |
| Recover transaction | Finish or roll back the pending install journal | Overwrite a locally edited mod |
| Restore defaults | Reset automation/download defaults after confirmation | Delete profiles, credentials, caches, or backups |

Potentially sensitive repairs create a settings recovery point under app data first. A repair is not described as successful until Health Center is refreshed.

## Interrupted synchronization

If the updater closed during install, `pending.json` remains in the profile state folder. Open Health Center and run **Recover transaction**. Close Farming Simulator 25 first. If recovery finds a locally edited ZIP, the backup is kept for manual restore from **Backups**.

## Black-screen startup

Keep holiday lighting off if the client area fails to render. 1.3.1 safeguards remain: no `BitmapCache` on the holiday overlay, rooted download views, startup milestone logging, and a ContentRendered shell check. A visible title bar alone does not prove the UI rendered.

## What recovery will never do automatically

- Delete personal mods, savegames, or backups
- Reset the entire configuration without approval
- Install an application update without signature, SHA-256, and user approval
