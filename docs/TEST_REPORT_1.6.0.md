# NanoFS25Updater 1.6.0 test report

**Version:** 1.6.0 development build  
**Agent:** Linux compile-and-test environment

## Commands and results

Baseline before 1.6.0 changes:

```text
dotnet build src/NanoFS25Updater.App/NanoFS25Updater.App.csproj -c Debug
dotnet build src/NanoFS25Updater.App/NanoFS25Updater.App.csproj -c Release
dotnet build src/NanoFS25Updater.Cli/NanoFS25Updater.Cli.csproj -c Release
dotnet test tests/NanoFS25Updater.UnitTests/NanoFS25Updater.UnitTests.csproj -c Release
dotnet test tests/NanoFS25Updater.IntegrationTests/NanoFS25Updater.IntegrationTests.csproj -c Release
```

- Debug App: succeeded, 0 warnings
- Release App: succeeded, 0 warnings
- Release CLI: succeeded, 0 warnings
- Unit tests: **163 passed**
- Integration tests: **23 passed**

After 1.6.0 implementation:

- Release App and CLI builds succeeded with 0 warnings.
- Unit tests: **178 passed**
- Integration tests: **23 passed**
- win-x64 self-contained publish of App and CLI succeeded under `/tmp` on this agent.
- CLI `communities --json` returned the featured Impulse 101 community.

## New automated coverage

- Community defaults, store round-trip, and search
- Share export secret exclusion, preview warnings, and malicious field rejection
- Announcement JSON/RSS sanitization
- Event time-zone and daylight-saving conversion
- Discord webhook URL validation, payload formatting, rate limit, retry delay, and category gates
- Rich Presence privacy and path redaction
- Community image format/size rejection
- Directory listing kinds
- Multiplayer preparation honesty
- Schema 4 migration backup
- Community navigation/source smoke and holiday `BitmapCache` guard

## Windows visual and upgrade matrix

| Check | Status |
| --- | --- |
| Fresh install UI walkthrough | **Gap** — requires Windows desktop |
| Upgrade 1.5.0 → 1.6.0 | **Gap** — migration unit-tested; GUI upgrade not run |
| Community Hub, Announcements, Events, Privacy settings | **Gap** — source/XAML compiled; not visually verified |
| Discord unavailable / offline startup | **Gap** — failure paths implemented; GUI not run |
| Installer and portable package | **Pass (local, unpublished)** — `artifacts/v1.6.0/` contains Setup, Portable ZIP, and SHA256SUMS. Installer was compiled with Wine Inno Setup; it was not installed or visually tested on Windows. |
| UI Automation smoke | **Gap** |

**Release gate:** human Windows verification remains required. Do not claim those tests passed.

## Manual checklist

1. Fresh start: shell renders; Community pages are reachable.
2. Confirm Impulse 101 is featured and no fabricated announcements appear.
3. Preview and reject a package that contains a feed code.
4. Enable Discord only after storing a webhook or application ID.
5. Upgrade a 1.5.0 data folder and confirm profiles, theme, and feed code remain.
