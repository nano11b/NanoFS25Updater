# Community integration

Community features are optional. NanoFS25Updater remains usable without Impulse 101 membership, Discord, or a Seven Labs account.

## Community Hub

The Hub stores local community profiles under app-data `community/communities.json`. New installations include **Impulse 101** as the featured community, with these public resources:

- `https://impulse101.cc/`
- `https://impulse101.cc/servers/`
- The existing public status feed `https://impulse101.cc/api/fs25/`

No Discord invitation, announcement feed, or event feed is preconfigured for Impulse 101 because those authorized endpoints were not available during 1.6.0 development. The Hub does not invent announcements, events, or invitations.

Users can add, edit, favorite, search, switch, and remove additional communities. Impulse 101 stays available as the featured default. External links open only after the user chooses them. URLs must be HTTP or HTTPS without credentials. Discord invitations must be HTTPS `discord.gg` or `discord.com/invite` links.

## Impulse 101 status

When the featured community is selected, the Hub reuses the existing live server snapshot: availability, map, required mods, player counts, and observed manifest changes. If the public feed is unavailable, synchronization still uses the same safeguards as before and the Hub reports that status could not be refreshed.

## Announcements

Authorized JSON or RSS/Atom feeds can be attached to a community. Retrieved items are sanitized to plain text, cached with a timestamp, and shown with source, category, unread, pin, and dismiss state. Offline viewing uses the last successful cache. Unavailable feeds produce an empty or cached state; they do not fabricate items.

## Events

Users can add local events with a time zone. Optional JSON event feeds use the same validation limits as announcement feeds. Display converts stored UTC instants into the event time zone, including daylight-saving offsets. Reminders are local in-app notifications only. The updater does not RSVP or write external calendars.

## Directory

The directory lists local server profiles and labels them as user-configured, featured, or listed. No hosted Seven Labs directory is configured, so the application does not invent public listings or scan the internet for private servers.

## Shareable packages

- `.nanofs25server`
- `.nanofs25community`

Packages include schema version, public endpoints, and non-secret metadata. They never include feed codes, webhook URLs, tokens, or personal filesystem paths. Import requires a preview and explicit approval. Import does not download mods, launch the game, enable automation, or edit `gameSettings.xml`.

## Branding

A community may store an optional accent color and a validated local logo. Images must be PNG, JPEG, GIF, or WebP and stay within the documented size limits. Community branding does not replace NanoFS25Updater or Seven Labs identity and is not drawn during startup.

## Failure isolation

Community HTTP, feeds, images, and Discord calls run independently of the synchronization engine. A failed community request does not block Dashboard rendering or mod synchronization.
