# NanoFS25Updater 1.3.0 startup black-screen regression

**Status:** Root cause identified and fixed in tree (pending Windows visual verification before release publish).  
**Versions:** Broken in **1.3.0**; fix targeted as **1.3.1**.  
**Last known good:** **1.2.3**.

## Summary

After the 1.3.0 overhaul, some Windows installs opened a window whose **native title bar** (icon, title, minimize/maximize/close) was visible while the **entire WPF client area stayed black**. Sidebar, dashboard, and controls did not appear. The process could still be alive.

## How the issue was investigated

1. Compared `v1.2.3` → `v1.3.0` App/XAML/startup diffs (`App.xaml`, `MainWindow.xaml`, `Styles.xaml`, `Pages.xaml`, `HolidayLightsOverlay.cs`, view-model init).
2. Reviewed prior startup fix `791fe63` (CollectionViewSource / unhandled exceptions) — those guards remain intact in 1.3.0; this regression is separate.
3. Correlated symptoms with calendar and settings: it is December; 1.2.3 users who enabled **Holiday lighting** keep `HolidayLights: true` across upgrade; lights are therefore active on 1.3.0.
4. Confirmed 1.3.0 introduced `CacheMode = new BitmapCache(1.0)` on each holiday-light bulb inside a **full-window overlay Canvas** (`docs/OVERHAUL_1.3.0.md` Phase 7 explicitly lists this change).
5. Cross-checked known WPF defects: `BitmapCache` in a window (especially with hide/show, tray minimize, or certain GPU drivers) can stop client-area composition while chrome remains — matching “title bar OK, content black” reports ([dotnet/wpf#2158](https://github.com/dotnet/wpf/issues/2158), [dotnet/wpf#4276](https://github.com/dotnet/wpf/issues/4276)).
6. Attempted Wine launch of the published 1.3.0 portable for extra signal; Wine FailFast’d in text shaping (`TypefaceMap`) and could not reproduce the GPU composition failure. **No headed Windows host was available in this environment for visual proof.**

## Root cause

**Primary:** `HolidayLightsOverlay` in 1.3.0 applied **`BitmapCache` to every animated bulb** drawn on a stretched, hit-test-invisible Canvas that covers the main shell. That overlay sits above the sidebar and content grid. When WPF hardware composition mishandles those cached visuals, the **client area goes black** even though the HWND chrome still paints.

**Why 1.3.0 introduced it:** Phase 7 performance pass added resize debounce **and** `BitmapCache` to reduce holiday-light redraw cost (`HolidayLightsOverlay.cs`, overhaul checklist). Debounce is fine; `BitmapCache` is not safe on this overlay.

**Contributing / defensive issues addressed in the same fix:**

- `ToneBrush` (`StatusToneBrushConverter`) was registered in `App.xaml` *after* `Pages.xaml` was merged. Page templates reference `{StaticResource ToneBrush}`. Deferred lookup usually works, but registering the converter in `Styles.xaml` (merged before pages) removes a fragile ordering hazard.
- Startup failures could leave operators without clear milestones in the activity log.

**Ruled out / not the primary cause:**

- CollectionViewSource NRE from `791fe63` — fields remain rooted; transfer view tests still guard this.
- Intentionally black theme tokens — dark `Canvas` is `#121A16`, but sidebar/surface would still show if the visual tree composed; reports describe **no** sidebar/content.
- Permanent hardware-acceleration disable — not applied; removing `BitmapCache` is the correct fix.
- Requiring users to delete `settings.json` — not required; existing 1.2.3 settings remain compatible.

## Affected files and components

| Area | File | Role |
|------|------|------|
| Overlay | `src/NanoFS25Updater.App/HolidayLightsOverlay.cs` | Introduced `BitmapCache`; fixed by removing it and clearing lights when hidden |
| Shell | `src/NanoFS25Updater.App/MainWindow.xaml` / `.cs` | Hosts overlay; added ContentRendered shell check |
| Resources | `Styles.xaml`, `App.xaml` | ToneBrush registration order |
| Startup | `App.xaml.cs`, `MainViewModel.cs` | Milestone logging + startup failure messaging |
| Tests | `tests/.../HolidayLightsOverlayTests.cs` | Source-level regression guards |

## Changes implemented

1. **Removed all `BitmapCache` / `CacheMode` usage** from holiday lights.
2. Set overlay `Background` to transparent; stop animations and clear children when the overlay becomes invisible or unloads (avoids leaving cached/animated visuals after tray hide or December gate off).
3. Registered `ToneBrush` in `Styles.xaml` before `Pages.xaml` merges; removed duplicate App/Window registrations.
4. Logged startup milestones (`Application startup`, DI, window create/show, settings/theme, detection, initial page, ContentRendered, completion).
5. Surfaced a startup MessageBox if window construction fails before show; banner guidance if ContentRendered reports a zero-sized/invisible root.
6. Version/changelog prep for **1.3.1** (no release/update-server publish in this change set).

## Regression tests added

Source-level unit tests (Linux CI–compatible, same pattern as `TransferViewSourceTests`):

- Holiday lights source must not contain `BitmapCache` / `CacheMode`, must use transparent background and visibility cleanup.
- `ToneBrush` must live in `Styles.xaml`; `App.xaml` must merge Styles before Pages.
- Startup milestone / ContentRendered / shell-failure hooks must remain in App, MainWindow, and MainViewModel.

## Build and test results (this environment)

| Check | Result |
|-------|--------|
| `dotnet build` App Release | Pass (after fix) |
| Unit tests | Run as part of verification |
| Integration tests | Run as part of verification |
| Portable/installer rebuild | Optional local artifacts; not published |
| Windows GUI / UI Automation | **Not available** — cannot claim visual verification here |
| Wine portable smoke | FailFast in font shaping; not a valid WPF GPU repro |

## Verified screenshots

**Not captured on a Windows desktop in this agent environment.** Operators should attach before/after screenshots on Windows (holiday lights on, dark theme, tray minimize/restore) before publishing 1.3.1.

## Remaining issues / limitations

- Visual confirmation on real Windows hardware is still required before tagging/publishing 1.3.1 and pushing the update-server KV.
- Automated WPF UI Automation smoke tests need a Windows test host; they are not executable on the Linux CI image.
- Holiday lights remain available in December when enabled; without `BitmapCache` they may cost slightly more CPU during resize — debounce is retained to mitigate thrash.
- Hardware acceleration remains enabled by default (intentionally).

## Operator verification checklist (Windows)

1. Upgrade from 1.2.3 with `HolidayLights: true` in December → UI must show sidebar + dashboard (not black).
2. Fresh install, lights off → same.
3. Toggle holiday lighting in Settings → Appearance; resize window; minimize to tray and restore.
4. Offline / unreachable server / missing mods folder → shell still renders promptly.
5. Light, Dark, and System themes.
6. Confirm Activity log contains startup milestones ending in `Startup completed.`
