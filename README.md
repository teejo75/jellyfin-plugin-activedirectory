# Jellyfin Active Directory Plugin

LDAP-based Active Directory authentication for Jellyfin with just-in-time user
provisioning, a configurable default user policy, and an optional scheduled
task that prunes Jellyfin users no longer present in AD.

Targets Jellyfin **10.11.x** (`targetAbi: 10.11.0.0`), framework `net9.0`.

## Features

- **Search-then-bind** authentication against an AD domain controller.
- **TLS** support: StartTLS or LDAPS, optional bypass of certificate validation
  for self-signed lab environments.
- **JIT provisioning** — Jellyfin user is created on first successful AD login,
  with all policy fields seeded from the plugin configuration.
- **Admin auto-grant** — users in a configured AD group get `IsAdministrator`
  on provisioning.
- **Coexists with local users** — does not disable Jellyfin's built-in
  authentication; keep a break-glass local admin.
- **Lifecycle prune** — optional `IScheduledTask` that runs monthly and
  removes Jellyfin users provisioned by this plugin whose AD account no longer
  exists. Skips the run if the AD search returns zero users (mass-deletion
  guard).

## Configurable user-policy fields

Live TV access / management, media playback, audio/video/remux transcoding,
content deletion, downloading, sync transcoding, media conversion, collection /
subtitle / lyric management, remote access, remote control of other users,
shared device control, user preference access, library / channel / device
allowlists, max concurrent sessions, remote-client bitrate limit.

## Build

```
dotnet build Jellyfin.Plugin.ActiveDirectory.sln -c Release
```

The plugin DLL plus `System.DirectoryServices.Protocols.dll` are the artifacts
declared in `build.yaml`. Zip them along with `build.yaml` to produce a Jellyfin
plugin package.

## Install (sideload)

1. Build in Release mode.
2. Copy
   ```
   Jellyfin.Plugin.ActiveDirectory/bin/Release/net9.0/Jellyfin.Plugin.ActiveDirectory.dll
   Jellyfin.Plugin.ActiveDirectory/bin/Release/net9.0/System.DirectoryServices.Protocols.dll
   ```
   to `<datadir>/plugins/ActiveDirectoryAuthentication_0.1.0.0/`.
3. Restart Jellyfin.
4. *Dashboard → Plugins → Active Directory Authentication* — configure host,
   bind account, search base, and user-policy defaults.

## Configuration outline

| Section | Purpose |
|---------|---------|
| LDAP Server | Host, port, TLS mode, optional cert-validation bypass. |
| Service Account | Bind DN + password used to search the directory. Leave blank for anonymous. |
| Directory Search | Search base, user filter (`{username}` placeholder), username / display name attributes. |
| Admin Mapping | Exact group DN whose members get admin rights on JIT-creation. |
| Lifecycle | Toggle for the stale-user prune task. |
| Default User Policy | All policy fields applied at JIT-creation time. |

The plugin config XML is at `<datadir>/config/plugins/Active Directory Authentication.xml`.
The bind password is stored **plaintext** there — restrict filesystem access to
the Jellyfin service account.

## Known limitations

- **No retroactive policy updates.** Changing the policy template in the
  config UI affects only users created after the change. Existing user
  policies are not touched.
- **No password change** support. AD accounts must be managed in AD.
- **Plaintext bind password** in the plugin config XML. Acceptable for a
  service account on a locked-down host; revisit if your threat model differs.
- **AdminGroupDn is an exact-match check**, not nested-group expansion. If you
  rely on transitive admin group membership, list the leaf group directly.

## License

GPL-3.0-only, matching Jellyfin upstream.
