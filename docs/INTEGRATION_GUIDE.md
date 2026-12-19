# Integration guide

Built-in integrations are reviewed and optional.

## Server providers

Implement `IServerProvider` and register the profile provider identifier. Keep credentials out of profile export.

## Community providers

`ICommunityAnnouncementProvider`, `ICommunityEventProvider`, and `ICommunityDirectoryProvider` keep feeds outside synchronization. Unavailable feeds stay empty.

## Notification providers

In-app notifications and optional Discord webhooks are separate. Webhook URLs stay DPAPI-protected.

## Diagnostics

Game Log Analyzer and Mod Inspector are local, read-only tools. They do not upload files.

## Plugins

Runtime third-party plugin loading is deferred. Do not download or execute arbitrary extension code.
