# Windows release process

## Package

1. Run `./scripts/Build.ps1` for the build and tests.
2. Install [Inno Setup](https://jrsoftware.org/inno-setup/downloads) and review its licensing for your use.
3. Run `./scripts/Release.ps1`. It publishes WPF and CLI applications self-contained for win-x64 and produces an Inno installer, portable ZIP, and SHA256SUMS.txt in `artifacts/v` plus the version from `Directory.Build.props`.
4. Check installer setup and uninstaller in a clean Windows account or VM. Leave the normal app-data directory in place during upgrades so the DPAPI credential remains available to the same Windows user.

For a public release, sign the app, CLI, and installer with a trusted Seven Labs Authenticode certificate. Supply the Windows SDK SignTool path and certificate thumbprint via `-SignTool` and `-CertificateThumbprint`. The release script timestamps signatures. Check the signatures before release. Windows SmartScreen can warn about an unsigned or low-reputation binary.

## Signed application updates

Provision an RSA 3072-bit or stronger release-signing key, keeping the private key under release-operator control. Place the PEM-encoded SubjectPublicKeyInfo public key at `release-public.pem` within the user's updater data directory via a trusted provisioning channel. Configure the app’s **Signed manifest HTTPS URL** and channel.

Host the packaged installer and release manifest at reachable HTTPS endpoints. Use `scripts/New-UpdateManifest.ps1` with the installer, its HTTPS URL, version, channel, notes file, private-key PEM, and output path. The script signs the exact UTF-8 JSON payload inside the envelope. The stable channel rejects prerelease versions. Record the final installer hash after Authenticode signing.

The updater delegates replacement to the Inno upgrade wizard. Before an existing file is overwritten, setup saves it in its temporary rollback folder and attempts to restore it if installation fails cleanly. Preserve the last successful signed installer as a recovery route for an interrupted setup process or a release that fails after a successful install. The portable ZIP is updated by extracting a newly verified release to a fresh folder. Signing and a production update endpoint have not been provisioned.

For GitHub Releases, publish the signed manifest at a stable direct HTTPS URL or use a trusted distribution endpoint. The app accepts bounded HTTPS redirects to GitHub’s standard release asset domains for installers signed into the manifest. The downloaded binary must match the digest in the signed record.

