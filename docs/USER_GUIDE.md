# Player guide

1. Run the Windows installer, or extract the portable ZIP into a folder your Windows account can write to. Open Nano’s FS25 Updater.
2. In setup, confirm your Farming Simulator 25 installation. Browse to the installation folder if Steam or the platform metadata could not find it.
3. Confirm the FS25 user-data folder. If no settings file exists, start and close FS25 once. Select your own gameSettings.xml if you use a custom profile.
4. Connect to Impulse 101 through the built-in public community feed. For a custom server, enter the code supplied privately by that server’s administrator. The official game and launcher may still require normal account sign-in.
5. Review the required ZIPs. Use **Preview sync** for a dry-run summary, then **Synchronize Server Mods** with FS25 closed. Downloads may be large if the server requires the full pack. Verified archives may be reused from the profile download cache or the shared library cache.
6. Review the readiness checklist on the Dashboard and the Mod Manager. Install any **Platform DLC** entries using your edition’s storefront. Use **Join Server** to launch FS25 and copy the live server name, then paste or search for it in **Multiplayer → Join Game** (Farming Simulator 25 does not support connect-by-IP from the launcher).

The sidebar is grouped into Overview, Mods, Community, Automation, Management, and Application. **Community Hub** stores optional community profiles and shareable packages. **Announcements** and **Events** stay empty until you add an authorized feed or a local event. **Servers** lists configured profiles (live status for the active profile; cached status for others). **Health Center** reports configuration, disk, cache, and recovery findings. **Automation** and **Scheduler** run only after you enable rules or jobs; file-changing automation needs explicit permission. **Mod Library** indexes known archives and named collections. **Storage** reports disk use for mods, caches, and backups. **Notifications** keeps an in-app history; tray toasts remain optional. **Statistics** shows local measurements only.

Launch modes include Launch Game, Check and Launch, Synchronize and Launch, Prepare Selected Server, and Launch Without Server Checks. Optional checks can be bypassed, but unresolved compatibility warnings stay visible. The updater still does not join multiplayer for you.

Settings are organized by category (General, Appearance, Farming Simulator 25, Server Profiles, Downloads, Synchronization, Backups and Storage, Notifications, Privacy and Integrations, Application Updates, Advanced, Diagnostics). Discord Rich Presence and webhooks stay off until you enable them under Privacy and Integrations. You can validate folder access, set a shared bandwidth cap across parallel downloads, configure refresh intervals and sync schedules (interval / daily / weekly with optional maintenance hours), import/export non-secret server profiles, optionally prune old backups, move the app to the notification area, and run setup again. Automatic installation, startup with Windows, and the tray are opt-in. Automatic installation runs only after setup is complete, only when that option is enabled, only after a live server check, only inside any configured maintenance window, and only while the game is closed. New installations start with the dark theme. Light and system themes remain available, and a saved theme is kept.

The Server page shows feed freshness, response latency, and history windows (24h / 7d / 30d). Those counts only reflect checks while the updater was running — not guaranteed server uptime or in-game ping. Stale or cached details are labeled so they are never mistaken for a live check. The Downloads page separates queued, active, failed, and completed transfers.

The dashboard shows the installed game version when the executable contains a version resource, and notes when that version differs from the version reported by the server. Xbox and Microsoft Store editions are labeled when their install path identifies them. If the game does not start from the updater, launch that edition from the Xbox app or Microsoft Store.

If the server cannot be reached, the updater shows the last successful check and compares local files with that saved list. Synchronization stays unavailable until a live check succeeds.

Use **Backups** to restore a replaced or archived ZIP. Use **Help and Support** to export sanitized diagnostics.

Uninstallation preserves application settings, downloads, and backups. To clean them up, open **Settings → Open app data**, exit the updater, and copy important backups before deleting the updater’s app-data folder. This action removes the app’s settings, protected feed code, cache, and activity. Your active mod folder and savegames are outside that app-data folder unless you explicitly selected an overlapping directory.

