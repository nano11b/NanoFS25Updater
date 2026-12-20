# Migration plan — 2.0.0

## Schema

- 1.6.0 writes settings schema **4**.
- 2.0.0 writes settings schema **5**.
- Loading a schema 4 document copies `settings.json` to `settings.json.schema4.bak` before rewriting schema 5.

## Preserved data

Server profiles, community profiles, Discord settings, credentials, automation rules, scheduled jobs, caches, backups, history, and notification preferences stay in their existing files. Community data remains additive under app-data/community.

## New field

`HiddenDashboardCards` defaults to empty, which keeps the current Dashboard cards visible.

## Failure behavior

If migration cannot write the new document, the schema backup remains. Invalid JSON still moves to `settings.json.invalid` and loads defaults, matching earlier versions.

## Safe mode

`--safe-mode` does not migrate, delete, or rewrite settings. It only isolates optional process features for the current run.

## Rollback

Install 1.6.0 from the published GitHub release if a 2.0.0 development build must be abandoned. 1.6.0 will ignore unknown schema 5 fields if it can still read the document; keep the schema 4 backup until 2.0.0 is accepted.
