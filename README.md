# Nano’s Easy Updater for FS25 Servers

Seven Labs · 1.0.2 · Windows x64

Nano’s FS25 Updater prepares your installed game to join a dedicated Farming Simulator 25 server. It locates the active mods directory, compares the server’s active list to local ZIPs, downloads required files, verifies their original bytes, and backs up replaced archives. The default profile is **Impulse101 - NYC**.

## Players

Open `NanoFS25Updater-Setup-win-x64.exe`, or extract the portable ZIP and run `NanoFS25Updater.App.exe`. The CLI, `nanofs25updater.exe`, is included in both packages. Builds are self-contained. The preconfigured Impulse 101 server uses the public community API and does not need a feed access code. Custom GIANTS servers may require a code. Use the game’s multiplayer browser to join.

See the [player guide](docs/USER_GUIDE.md) and [troubleshooting](docs/TROUBLESHOOTING.md). You can inspect the ZIP and installer digests in `SHA256SUMS.txt`.

## Build and test

From this folder with .NET 10 SDK and PowerShell installed:

```powershell
./scripts/Build.ps1
./scripts/Release.ps1
```

The release script also needs an installed Inno Setup compiler. The two release packages and digest file are placed in `artifacts/v1.0.2`.

- [Architecture and provider contracts](docs/ARCHITECTURE.md)
- [Development and testing](docs/DEVELOPMENT.md)
- [Server configuration](docs/SERVER_CONFIGURATION.md)
- [Synchronization and checksums](docs/SYNCHRONIZATION.md)
- [Security and privacy](docs/SECURITY.md)
- [Release process and signing](docs/RELEASE_PROCESS.md)
- [Final development report](docs/DEVELOPMENT_REPORT.md)

This is independent community software by Seven Labs. GIANTS Software and GPortal are unaffiliated.

