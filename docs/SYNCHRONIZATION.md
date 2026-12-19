# Mod synchronization

The active `Mods` list is authoritative. A complete pack or public listing can include inactive content. The engine selects only required ZIPs. An absent or invalid manifest blocks installation. The app distinguishes unknown metadata from verified compatibility.

## Checksums

The observed GIANTS server hashes are MD5 over the exact archive bytes **followed by the UTF-8 filename stem**. This was confirmed against three different live ZIPs. Raw MD5 returned a different value for each. The engine streams the file into SHA-256, raw MD5, and the GIANTS calculation. Raw MD5 or SHA-256 is selected only when an endpoint explicitly labels the checksum algorithm. Missing or unknown checksums leave compatibility unverified. SHA-256 independently checks staging, backups, installed bytes and stored cache content. See the [GIANTS hash reference](https://github.com/DJWoodZ/farming-simulator-hash#algorithm).

The installed version comes from the localized `modDesc.xml` inside the ZIP. Version text is compared as dotted numbers, so `1.0` and `1.0.0.0` are the same version. A matching checksum marks the archive up to date even when the version text is formatted differently, because the bytes are the published archive. A matching version and filename can still fail the checksum. A newer archive can be incompatible. Different bytes with an older local version are reported as outdated. Platform-managed DLC requires the player’s storefront and entitlement. The updater checks a recent FS25 log from the selected profile for a matching version and hash, along with the corresponding installed DLC asset. If the file was changed after the log, or the evidence is missing, the row remains Platform DLC. Run FS25 once to refresh its log after installing DLC.

## Transfer and installation

- Download changed or missing mods using public individual links, at two concurrent transfers by default. Optional adaptive concurrency stays within the configured 1–6 limit and drops toward one worker after repeated failures. A shared token-bucket bandwidth gate applies the KiB/s cap across workers. Fallback uses the outer ZIP for filenames that could not be fetched individually; the desktop app confirms before downloading a complete pack.
- The desktop **Preview sync** action builds an intelligent plan: download, reuse verified cache, replace after backup, or leave personal files untouched. Installation still revalidates the live manifest.
- Cache the outer pack when the active fingerprint matches and the needed archives have known checksums. The cache itself must pass SHA-256 before reuse, and extracted archives are verified again. A manifest change invalidates cache reuse.
- After a verified download (or profile-cache hit), archives are also stored in the shared SHA-256 content-addressed library under app data. Later syncs for any profile may copy a matching object into the profile download cache after re-verification. Hard links are not used.
- Desktop **Preview sync** runs a check and summarizes pending work without downloading or installing (parity with CLI `--dry-run` intent). Switching servers from the Servers browser also builds a switch preview banner; `gameSettings.xml` is never edited automatically during a switch.
- Resume keys are per archive (URL + server hash + size). Validator-matched HTTP ranges reuse partial downloads only with a strong ETag and a validated 206. A host returning a full response drains the partial and restarts. Download limits, inactivity deadlines, retries, and cancellation bound resource use.
- Check the active list again before installation. The engine stages bytes beside the destination, makes and verifies a backup when replacing an existing mod, records recovery state, installs with a same-volume move, and verifies the installed file. The final check reports server changes that race installation.
- Preserve personal ZIPs. Retired managed files stay in place until explicitly archived. **Archive all unrelated** is opt-in and moves unrelated ZIPs into verified recoverable backups. Restore also backs up the existing archive if it needs replacement.

The complete pack may be several gigabytes even when only one missing mod needs fallback. Allow storage for the cached pack, chosen ZIPs, staging, and backed-up ZIPs. It is safe to remove the updater’s download cache when no job is active. Backups are retained until the player chooses to remove them.

