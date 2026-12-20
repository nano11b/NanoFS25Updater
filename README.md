# Nano’s Easy Updater for FS25 Servers

Seven Labs · 2.0.0 · Windows x64

Nano’s FS25 Updater prepares your installed game to join a dedicated Farming Simulator 25 server. It locates the active mods directory, compares the server’s active list to local ZIPs, downloads required files, verifies their original bytes, and backs up replaced archives. The default profile is **Impulse101 - NYC**. Version 2.0.0 consolidates the 1.6.0 community layer and adds compatibility analysis, a mod inspector, a game log analyzer, server comparison, a Recovery Center, and safe mode — see [`docs/RELEASE_NOTES_2.0.0.md`](docs/RELEASE_NOTES_2.0.0.md) and [`docs/DEVELOPMENT_REPORT_2.0.0.md`](docs/DEVELOPMENT_REPORT_2.0.0.md). This branch is a development build and is not a published release.

The updater changes mod archives and, when you approve it, the active mods directory in `gameSettings.xml`. It does not update the game itself or replace the platform launcher’s own update process.

## Players

Open `NanoFS25Updater-Setup-win-x64.exe`, or extract the portable ZIP and run `NanoFS25Updater.App.exe`. The CLI, `nanofs25updater.exe`, is included in both packages. Builds are self-contained. The preconfigured Impulse 101 server uses the public community API and does not need a feed access code. Custom GIANTS servers may require a code. Use the game’s multiplayer browser to join.

See the [player guide](docs/USER_GUIDE.md) and [troubleshooting](docs/TROUBLESHOOTING.md). You can inspect the ZIP and installer digests in `SHA256SUMS.txt` when a release package is produced.

## Build and test

From this folder with .NET 10 SDK and PowerShell installed, on Windows:

```powershell
./scripts/Build.ps1
./scripts/Release.ps1
```

On Linux, the desktop UI can be compiled but not run:

```bash
dotnet build src/NanoFS25Updater.Cli/NanoFS25Updater.Cli.csproj -c Release
dotnet build src/NanoFS25Updater.App/NanoFS25Updater.App.csproj -c Release
dotnet test tests/NanoFS25Updater.UnitTests/NanoFS25Updater.UnitTests.csproj -c Release
dotnet test tests/NanoFS25Updater.IntegrationTests/NanoFS25Updater.IntegrationTests.csproj -c Release
```

The release script also needs an installed Inno Setup compiler. The two release packages and digest file are placed in `artifacts/v2.0.0`.

Application updates default to the Seven Labs update server at [updates.seven-labs.com](https://updates.seven-labs.com). See [update-server/](update-server/) and the [release process](docs/RELEASE_PROCESS.md).

- [Architecture and provider contracts](docs/ARCHITECTURE.md)
- [Community integration](docs/COMMUNITY_INTEGRATION.md)
- [Discord integration](docs/DISCORD_INTEGRATION.md)
- [Community profile format](docs/COMMUNITY_PROFILE_FORMAT.md)
- [Automation guide](docs/AUTOMATION_GUIDE.md)
- [Recovery guide](docs/RECOVERY_GUIDE.md)
- [Development and testing](docs/DEVELOPMENT.md)
- [Server configuration](docs/SERVER_CONFIGURATION.md)
- [Synchronization and checksums](docs/SYNCHRONIZATION.md)
- [Security and privacy](docs/SECURITY.md)
- [Release process and signing](docs/RELEASE_PROCESS.md)
- [Final development report](docs/DEVELOPMENT_REPORT.md)

This is independent community software by Seven Labs. GIANTS Software and GPortal are unaffiliated.
