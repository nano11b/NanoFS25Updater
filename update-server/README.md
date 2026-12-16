# NanoFS25Updater update server

Cloudflare Worker that hosts the signed application-update manifests consumed by the desktop client.

- Public URL: `https://updates.seven-labs.com`
- Stable manifest: `https://updates.seven-labs.com/v1/channels/stable/latest.json`
- Beta manifest: `https://updates.seven-labs.com/v1/channels/beta/latest.json`

Installer binaries remain on GitHub Releases. The Worker only serves the RSA-PSS signed JSON envelope.

## Publish a channel manifest

1. Build release artifacts with `./scripts/Release.ps1`.
2. Publish the GitHub release assets.
3. Sign the envelope:

```powershell
./scripts/New-UpdateManifest.ps1 `
  -Installer artifacts/v1.2.3/NanoFS25Updater-Setup-win-x64.exe `
  -InstallerUrl https://github.com/nano11b/NanoFS25Updater/releases/download/v1.2.3/NanoFS25Updater-Setup-win-x64.exe `
  -Version 1.2.3 `
  -Channel stable `
  -NotesFile notes.txt `
  -PrivateKeyPem /path/to/release-private.pem `
  -Output stable-latest.json
```

4. Upload to the `nanofs25-updater-releases` KV namespace under key `channel:stable` (or `channel:beta`).

The release private key is operator-held and is never stored in this repository.
