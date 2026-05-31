# Jellyfin Active Directory Plugin

LDAP-based Active Directory authentication for Jellyfin with just-in-time user
provisioning, a configurable default user policy, and a daily synchronisation
that pulls active AD users into Jellyfin and disables/removes those gone from AD.

Targets Jellyfin **10.11.x** (`targetAbi: 10.11.0.0`), framework `net9.0`.

## Features

- **Search-then-bind** authentication against an AD domain controller.
- **TLS** support: StartTLS or LDAPS, optional bypass of certificate validation
  for self-signed lab environments.
- **JIT provisioning** — Jellyfin user is created on first successful AD login,
  with all policy fields seeded from the plugin configuration. Can be toggled
  off to rely on sync alone.
- **User synchronisation** — a daily `IScheduledTask` (and a manual "Synchronise
  now" button) enumerates AD users under the search base and:
  - creates Jellyfin accounts for active AD users,
  - re-enables previously disabled accounts that are active again,
  - disables (default) or deletes Jellyfin accounts that are disabled or no
    longer present in AD.
  Skips the run if the AD search returns zero entries (mass-change guard).
- **Admin auto-grant** — users in a configured AD group get `IsAdministrator`
  on provisioning (direct or nested membership).
- **Coexists with local users** — does not disable Jellyfin's built-in
  authentication; keep a break-glass local admin.
- **Test buttons** — validate the LDAP connection and preview the user search
  (base DN + filter) from the settings page.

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
   to `<datadir>/plugins/ActiveDirectoryAuthentication_<version>/`.
   Or run `package.ps1` and extract the produced `dist/*.zip` into
   `<datadir>/plugins/`.
3. Restart Jellyfin.
4. *Dashboard → Plugins → Active Directory Authentication* — configure host,
   bind account, search base, and user-policy defaults.

## Configuration outline

| Section | Purpose |
|---------|---------|
| LDAP Server | Host, port, TLS mode, optional cert-validation bypass. |
| Service Account | Bind DN + password used to search the directory. Leave blank for anonymous. |
| Directory Search | Search base, user filter (`{username}` placeholder), username / display name attributes. |
| Admin Mapping | Group DN whose members get admin rights on provisioning (direct or nested). |
| User Synchronisation | JIT toggle, daily-sync toggle, disable-vs-delete, sync filter, and a manual "Synchronise now" button. |
| Default User Policy | All policy fields applied at provisioning time. |

The plugin config XML is at `<datadir>/config/plugins/Active Directory Authentication.xml`.
The bind password is stored there **encrypted** with a machine-bound AES-256-GCM
key (set it via the settings page, not by editing the XML).

## Known limitations

- **Policy changes are not automatic for existing users.** Editing the policy
  template affects users provisioned afterwards. Use the **Apply policy to
  existing users** button to push changes to already-created accounts.
- **No password change** support. AD accounts must be managed in AD.
- **Admin membership is evaluated at provisioning time**, not on every login.
  Re-run a sync or re-apply policy if admin group membership changes.
- **Bind password is machine-bound.** Moving the config XML to another host
  requires re-entering the bind password on that host.

## License

GPL-3.0-only, matching Jellyfin upstream.
