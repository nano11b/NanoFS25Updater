# Security and privacy

The updater runs as the current Windows user. It requires write access only to the selected mods folder, its own data area, and the FS25 settings XML if the user explicitly changes the override. It never changes the production server or writes local savegames. Game-running checks prevent mod replacement and configuration edits.

## Network and data

- Many dedicated-server feeds (including Impulse 101 mod downloads) still use **HTTP**. Archive checksums (GIANTS-MD5 / SHA-256) confirm that the bytes match the feed, but they **do not** authenticate the publisher or protect against an active network attacker on the path. Prefer HTTPS with certificate validation when the host supports it. The UI transport label distinguishes HTTPS status feeds from HTTP download origins.
- TLS certificate validation is never disabled. Application-update downloads require HTTPS, refuse credentials in URLs, and only follow a short allow-list of same-origin or GitHub release-asset redirects.
- Endpoint configuration rejects embedded credentials and mismatched origins. Mod transfers do not auto-follow redirects. Public individual ZIPs must be under the configured server origin and its published mod directory.
- HTTP Range resume is used only with a strong ETag and a validated 206 response. When an origin ignores Range, partial `.part` files are drained so pause/resume cannot pretend continuation is safe.
- XML input is size-limited with DTD processing disabled and no external resolver. Public ZIP metadata, expansion, inner payload CRC, version, checksums, path traversal, duplicates, and reparse points are checked. The outer pack is read as a container, and inner mod ZIPs are stored byte-for-byte. A valid mod can still include scripts that FS25 will run. Only sync from a server you trust.
- User-provided feed codes are protected at rest with Windows DPAPI and scoped per server profile. Logs, diagnostics exports, and profile export JSON intentionally omit feed codes, credentials, raw private URLs, and absolute personal directory paths where possible. Player names and savegame contents are never collected.
- Generated file paths stay inside the selected directory. Executable version data is read from the detected game file and is not executed.
- Unreadable settings are preserved beside the settings file and replaced with defaults. Out-of-range stored intervals and download limits are restored to their defaults when settings are loaded.
- No external analytics, advertising, or tracking are enabled. Local statistics stay on disk. Optional automatic downloading, startup, and tray behavior are controlled by the user. Automatic synchronization remains opt-in and requires a live check, free disk space, completed setup, a closed game, and (when configured) an allowed schedule / maintenance window.
- Automation rules cannot execute shell commands or scripts. File-changing automation, scheduled sync, retry, and cache-maintenance actions require explicit permission flags. Settings schema upgrades copy the previous `settings.json` to a `.bak` file before writing schema 3.
- The shared mod library cache stores verified archives by SHA-256 under the app-data `library/objects` folder. Objects are re-hashed before reuse and copied with safe copies (hard links are not used). Corrupt objects are discarded. Collection export/import and server profile export never include feed codes.
- Server history, the in-app notification center, automation history, and local analytics are local files under app data. They do not leave the machine unless you enable an optional Discord webhook.
- Community packages and announcement feeds are untrusted input. HTML is sanitized to text, package size and schema are limited, and imported profiles never start downloads or change game settings.
- Discord webhook URLs are stored with Windows DPAPI and omitted from logs, diagnostics, and exports. Rich Presence stays off until enabled and never includes credentials or local paths.
- Settings schema upgrades copy the previous `settings.json` to a `.bak` file before writing schema 5.
- Mod Inspector and Compatibility read ZIP metadata only. Lua files are listed and never executed. Game logs stay local; exported reports redact paths and URLs.
- Safe mode is process-local. It does not delete settings or modify mods folders.
- Shared-cache cleanup preview refuses to treat a missing or unreadable index as permission to delete objects.

## Application updates

The app independently validates an RSA-PSS/SHA-256 signed release record against the embedded Seven Labs release public key, checks the recorded product, channel and version, downloads over HTTPS, and verifies the expected SHA-256 before opening the installer. Installation requires user approval. The release public key is a trust anchor shipped with the application and mirrored to `release-public.pem` in the local data directory. Manifests are fetched from the configured HTTPS update endpoint (default `https://updates.seven-labs.com`); never trust a key supplied by the manifest itself.

SHA256SUMS.txt helps check a file transfer. Windows publisher identity requires an Authenticode signature and trust chain. See the [release process](RELEASE_PROCESS.md).

