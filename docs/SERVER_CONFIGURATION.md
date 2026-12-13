# Server configuration

The initial profile selects **Impulse101 - NYC** using the configured GPortal origin. The feed code is separate. It is stored with Windows DPAPI for the current user after entry in the desktop app, or can be supplied per process with `NANOFS25_FEED_CODE`. Distribute the read-only feed code through a private channel. A distributable installer cannot keep a bundled credential private.

The app and CLI read `settings.json` from the app-data folder. New installations use the dark theme until a theme is saved. The CLI's `--profile` takes a separate non-secret JSON file:

```json
{
  "id": "my-farm",
  "displayName": "My Farm",
  "provider": "giants",
  "baseUrl": "https://fs25.example.org",
  "statsPath": "/feed/dedicated-server-stats.xml",
  "mapPath": "/feed/dedicated-server-stats-map.jpg",
  "savePath": "/feed/dedicated-server-savegame.html",
  "listingPath": "/mods.html",
  "packPath": "/all_mods_download",
  "preferIndividual": true,
  "useGiantsArchiveHash": true,
  "statsSeconds": 60,
  "mapSeconds": 300,
  "manifestSeconds": 900
}
```

Use a blank listing path for a profile with no public directory. Use a blank pack path if the host disallows pack downloads. A profile's optional `modsDirectory` controls the folder the updater sees. Match that location to the game's active `gameSettings.xml`. In the desktop app, changing the game’s active directory requires approval and saves an XML backup.

## Observed endpoint behavior

| Endpoint | Result |
| --- | --- |
| Statistics XML | HTTP 200. `Server` attributes included `game`, `version`, `mapOverviewFilename`, `mapSize`, `mapName`, `name`, and `dayTime`. `Slots` exposed `capacity` and `numUsed`. `Mods/Mod` exposed `name`, `author`, `version`, `hash`, and the display title as element text. |
| Map JPEG | HTTP 200, JPEG, 512-pixel request. Feed responses and cached previews are labeled in the dashboard. |
| Career savegame | HTTP 200, XML with the `careerSavegame` root. The app optionally displays its `settings/mapTitle`. |
| Vehicles and economy | HTTP 200 XML despite the `.html` route. Roots were `vehicles` and `economy`. The Server page can display counts of vehicle and economy entries. |
| Public mod listing | HTTP 200. The initial probe found 194 links including duplicate responsive-menu links. The provider deduplicates canonical same-origin ZIP paths. |
| Individual ZIP | Public links under `/mods/` returned archive bytes. A 4-byte range probe received HTTP 200 without Content-Range or ETag. |
| Complete pack | The host returned 501 for HEAD. A range GET returned HTTP 200 with 4,549,794,535 advertised bytes, no Content-Range and no ETag. The probe closed without transferring the full archive. |

The stats feed included 100 entries, including three DLC entries, during development. The response exposed no per-mod download URL, size, or dependency list. The application ignores player names, farm ownership, vehicles and similar detailed data in the stats response. It does not persist or install savegames. Optional endpoints never gate mod sync.

The chosen host serves HTTP. If your provider offers a correctly configured HTTPS address, update the profile endpoint and enter its feed code locally for the new origin.

