# Windows release process

## Package

1. Run `./scripts/Build.ps1` for the build and tests.
2. Install [Inno Setup](https://jrsoftware.org/inno-setup/downloads) and review its licensing for your use.
3. Run `./scripts/Release.ps1`. It publishes WPF and CLI applications self-contained for win-x64 and produces an Inno installer, portable ZIP, and SHA256SUMS.txt in `artifacts/v` plus the version from `Directory.Build.props`.
4. Check installer setup and uninstaller in a clean Windows account or VM. Leave the normal app-data directory in place during upgrades so the DPAPI credential remains available to the same Windows user.

For a public release, sign the app, CLI, and installer with a trusted Seven Labs Authenticode certificate. Supply the Windows SDK SignTool path and certificate thumbprint via `-SignTool` and `-CertificateThumbprint`. The release script timestamps signatures. Check the signatures before release. Windows SmartScreen can warn about an unsigned or low-reputation binary.

## Signed application updates

The production update endpoint is the Cloudflare Worker documented in `update-server/`. Clients default to `https://updates.seven-labs.com/v1/channels/stable/latest.json` and verify envelopes with the embedded Seven Labs release public key (`ReleaseTrust.PublicKeyPem`). The same key is mirrored to `release-public.pem` under the updater data directory for operator visibility.

Keep the RSA 3072-bit (or stronger) release private key under release-operator control. Do not commit it. Host packaged installers on GitHub Releases (or another HTTPS origin allowed by the download redirect policy). Sign the release envelope with `scripts/New-UpdateManifest.ps1`, then write the JSON to the `nanofs25-updater-releases` KV key `channel:stable` or `channel:beta`. The stable channel rejects prerelease versions. Record the final installer hash after Authenticode signing.

The updater delegates replacement to the Inno upgrade wizard. Before an existing file is overwritten, setup saves it in its temporary rollback folder and attempts to restore it if installation fails cleanly. Preserve the last successful signed installer as a recovery route for an interrupted setup process or a release that fails after a successful install. The portable ZIP is updated by extracting a newly verified release to a fresh folder.

The app accepts bounded HTTPS redirects to GitHub’s standard release asset domains for installers signed into the manifest. The downloaded binary must match the digest in the signed record.

