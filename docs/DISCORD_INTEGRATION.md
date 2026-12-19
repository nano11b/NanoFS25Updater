# Discord integration

Discord support is optional and disabled by default.

## What is implemented

- User-opened Discord invitation links after URL validation.
- Optional incoming webhooks using Discord's documented HTTPS webhook endpoint.
- Optional Rich Presence through the Discord desktop client's local IPC, using a user-supplied Discord application ID.

The desktop application does not contain a bot token, does not log in as a user, and does not use undocumented private Discord APIs.

## Rich Presence

Official Discord documentation currently describes Rich Presence without account login as desktop RPC to a running Discord client, identified by a registered application ID. 1.6.0 asks the user for that application ID. If Discord is not installed, not running, or IPC fails, the updater continues normally.

Privacy controls:

- Share selected server
- Share synchronization status
- Share community name
- Share current map
- Disable Rich Presence entirely

Presence text never includes feed codes, webhook URLs, filesystem paths, or server credentials.

The Discord Social SDK native package and a Seven Labs Discord application registration were not bundled. Presence therefore depends on the user's Discord desktop client and application ID.

## Webhooks

Webhook URLs are treated as credentials and stored with Windows DPAPI. They are omitted from logs, diagnostic exports, shared packages, and settings JSON.

Users can save, test, disable, and remove a webhook. Delivery uses:

- HTTPS POST to a validated Discord webhook URL
- `allowed_mentions.parse = []`
- Rate limiting and a short minimum interval
- Deduplication of identical messages
- Bounded retries for HTTP 429 and 5xx
- Local delivery history without the webhook URL

Categories are opt-in: manifest changes, new mods, availability, sync completed, sync failed, announcements, application updates, and maintenance.

No production Discord channel is contacted unless the user configures a webhook and enables the matching category.

## Authorization

Do not configure a live community Discord integration for release without explicit authorization.
