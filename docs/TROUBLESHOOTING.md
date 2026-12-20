# Troubleshooting

| Symptom | Action |
| --- | --- |
| Game installation not found | Browse to the folder containing FarmingSimulator2025.exe. Use Steam or your store client for editions that require a platform launch. Store installations protected by Windows may need manual launch. |
| Installed game version differs | The dashboard compares the executable version resource with the version reported by the server. Update the game through its own launcher or platform client. The updater does not install game patches. |
| Server unreachable | The updater retries a temporary server failure. If the server stays unreachable, it shows the last successful check when one is saved. Reconnect and check again before synchronizing. |
| Settings could not be read | An unreadable `settings.json` is copied to `settings.json.invalid` and defaults are loaded. Review the saved file if a previous preference is missing. |
| Health Center reports recovery | Close FS25, open Health Center, and run Recover transaction. See `docs/RECOVERY_GUIDE.md`. |
| Automation rule stopped | Three consecutive failures disable the rule. Review the failure reason, then re-enable it. File-changing rules also need Automation permissions. |
| Community feed unavailable | The Hub keeps the last cached announcements when present and otherwise stays empty. Synchronization does not depend on community feeds. |
| Discord Rich Presence missing | Enable it under Settings → Privacy and Integrations, enter a Discord application ID, and keep the Discord desktop client running. The updater continues if Discord is unavailable. |
| Shared profile import rejected | Preview the `.nanofs25server` or `.nanofs25community` file again. Packages that contain feed codes, webhook URLs, or unsupported schema versions are refused. |
| gameSettings.xml missing | Launch FS25 once and close it. Select the user-data profile from Settings. Redirected or OneDrive Documents may be elsewhere. |
| Mods folder unavailable | Reconnect storage, check folder permissions, or choose the underlying directory if a symbolic link is refused. An active but unavailable override needs correction. |
| Additional profiles detected | Select the exact user-data folder or gameSettings.xml that FS25 uses. Configure custom profile launch options in your game platform if applicable. |
| Stats fail or server appears unavailable | Confirm the server origin, read-only feed code, hosting status, and network reachability. |
| Checksum differs with the same version | Use the exact server ZIP. If it keeps failing, ask the administrator to verify the public ZIP and current active manifest agree. |
| Update stalls or needs a full pack | Check both storage locations for free space. Pause or cancel if needed. When individual ZIPs fail, the desktop app asks before downloading the complete pack. Many HTTP hosts do not grant safe Range resume, so Pause drains workers and Resume may restart incomplete archives. |
| Platform DLC appears in Mod Manager | Install or enable the appropriate licensed DLC through your platform. Run FS25 once after installation so its local log records the DLC version and hash. |
| Game still reports missing mods | Check that FS25 and the updater use the same profile. Check the mod version, local game version, DLC, and server browser filters. |
| Need to reverse a replacement | Close the game, open Backups, select a ZIP and choose Restore. |
| Need help from the admin | Export diagnostics from Help and Support. Review the support file before sharing. |
| Optional features misbehave after an upgrade | Restart the desktop app with `--safe-mode`. Settings and mods stay in place. Diagnostics remain available. |
| Game log findings look incomplete | The analyzer only reports supported patterns. Absence of findings is not proof that the game session was healthy. |

CLI exits with 0 for completed checks with verified requirements or successful utility commands (`profiles`, `jobs`, `cache-stats`, `activity`, `communities`, `announcements`, `events`, `inspect`, `logs`, `compare`, `recovery`, `compatibility`), 2 for incomplete verification, health attention, or changed requirements, 1 for operational failures, 64 for invalid options and 130 for cancellation.

