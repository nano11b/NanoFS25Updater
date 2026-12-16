# Security and privacy

The updater runs as the current Windows user. It requires write access only to the selected mods folder, its own data area, and the FS25 settings XML if the user explicitly changes the override. It never changes the production server or writes local savegames. Game-running checks prevent mod replacement and configuration edits.

## Network and data

- The initial server uses HTTP. A checksum from the same connection verifies agreement with the feed but cannot authenticate the publisher or protect against an active network attacker. Use HTTPS with a valid certificate when the host supports it.
- Endpoint configuration rejects embedded credentials and mismatched origins. Mod transfers reject redirects. Public individual ZIPs must be under the configured server origin and its published mod directory.
- XML input is size-limited with DTD processing disabled and no external resolver. Public ZIP metadata, expansion, inner payload CRC, version, checksums, path traversal, duplicates, and reparse points are checked. The outer pack is read as a container, and inner mod ZIPs are stored byte-for-byte. A valid mod can still include scripts that FS25 will run. Only sync from a server you trust.
- User-provided code is protected at rest with Windows DPAPI. Logs and support archives intentionally omit raw server URLs, code values, local directory paths, player names and savegames. The code is not distributed in the packages.
- Generated file paths stay inside the selected directory. Executable version data is read from the detected game file and is not executed.
- Unreadable settings are preserved beside the settings file and replaced with defaults. Out-of-range stored intervals and download limits are restored to their defaults when settings are loaded.
- No analytics or advertising are enabled. Optional automatic downloading, startup, and tray behavior are controlled by the user.

## Application updates

The app independently validates an RSA-PSS/SHA-256 signed release record against the embedded Seven Labs release public key, checks the recorded product, channel and version, downloads over HTTPS, and verifies the expected SHA-256 before opening the installer. Installation requires user approval. The release public key is a trust anchor shipped with the application and mirrored to `release-public.pem` in the local data directory. Manifests are fetched from the configured HTTPS update endpoint (default `https://updates.seven-labs.com`); never trust a key supplied by the manifest itself.

SHA256SUMS.txt helps check a file transfer. Windows publisher identity requires an Authenticode signature and trust chain. See the [release process](RELEASE_PROCESS.md).

