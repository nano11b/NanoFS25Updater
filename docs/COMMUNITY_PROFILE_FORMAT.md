# Community and server profile format

## Server package

Extension: `.nanofs25server`

```json
{
  "format": "nanofs25server",
  "schemaVersion": 1,
  "exportedAt": "2026-12-19T00:00:00Z",
  "communityId": "impulse101",
  "communityName": "Impulse 101",
  "server": {
    "id": "impulse101",
    "displayName": "Impulse101 - NYC",
    "provider": "giants",
    "baseUrl": "http://89.117.78.76:8200",
    "statsPath": "/feed/dedicated-server-stats.xml",
    "mapPath": "/feed/dedicated-server-stats-map.jpg",
    "preferIndividual": true,
    "useGiantsArchiveHash": true
  }
}
```

## Community package

Extension: `.nanofs25community`

```json
{
  "format": "nanofs25community",
  "schemaVersion": 1,
  "exportedAt": "2026-12-19T00:00:00Z",
  "community": {
    "id": "impulse101",
    "name": "Impulse 101",
    "website": "https://impulse101.cc/",
    "serverIds": ["impulse101"]
  },
  "servers": []
}
```

## Validation

- Maximum package size: 256 KiB
- Supported schema version: 1
- Base URLs must be HTTP or HTTPS without credentials
- Unknown or secret fields such as `feedCode`, `password`, `webhook`, `token`, and local directory paths are rejected
- Duplicate ids are imported under a new id after preview
- Signed publisher packages are not implemented in 1.6.0

Import never applies a package until the user reviews the preview and confirms.
