using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.ActiveDirectory.Configuration;

/// <summary>
/// Plugin configuration root.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>Gets or sets the LDAP server host name or IP.</summary>
    public string LdapHost { get; set; } = string.Empty;

    /// <summary>Gets or sets the LDAP server port.</summary>
    public int LdapPort { get; set; } = 389;

    /// <summary>Gets or sets the transport security mode.</summary>
    public LdapSecurityMode SecurityMode { get; set; } = LdapSecurityMode.None;

    /// <summary>
    /// Gets or sets a value indicating whether server certificate validation is bypassed
    /// when <see cref="SecurityMode"/> is StartTls or Ldaps. Off by default.
    /// </summary>
    public bool AllowInsecureTls { get; set; }

    /// <summary>
    /// Gets or sets the bind DN used to search the directory. Leave blank for anonymous bind.
    /// </summary>
    public string BindDn { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the bind password as a ciphertext blob produced by
    /// <see cref="Jellyfin.Plugin.ActiveDirectory.Security.ConfigEncryption.Protect(string?)"/>.
    /// </summary>
    /// <remarks>
    /// The configuration UI never sets this field via the standard config update path;
    /// it posts plaintext to the <c>BindPassword</c> API endpoint, which encrypts and
    /// saves. Legacy plaintext values from earlier plugin versions still work — the
    /// resolver falls back to using the stored value as-is when decryption fails.
    /// </remarks>
    public string BindPassword { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the search base DN, e.g. <c>OU=Users,DC=example,DC=com</c>.
    /// </summary>
    public string SearchBase { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the LDAP filter used to locate a user. The placeholder
    /// <c>{username}</c> is replaced with the supplied username at runtime.
    /// </summary>
    public string UserFilter { get; set; } = "(&(objectClass=user)(sAMAccountName={username}))";

    /// <summary>Gets or sets the attribute used as the canonical username.</summary>
    public string UsernameAttribute { get; set; } = "sAMAccountName";

    /// <summary>Gets or sets the attribute used for the user's display name.</summary>
    public string DisplayNameAttribute { get; set; } = "displayName";

    /// <summary>
    /// Gets or sets the DN of an AD group whose members get <c>IsAdministrator = true</c>
    /// when provisioned. Leave blank to never auto-grant admin.
    /// </summary>
    public string AdminGroupDn { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether <see cref="AdminGroupDn"/> should match
    /// transitively (i.e. nested group memberships). Uses the AD-specific LDAP matching
    /// rule OID <c>1.2.840.113556.1.4.1941</c>.
    /// </summary>
    public bool UseNestedGroupsForAdmin { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether a Jellyfin user is created on first
    /// successful AD login (just-in-time provisioning). When false, users must be
    /// created by the sync task before they can log in.
    /// </summary>
    public bool EnableJitProvisioning { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the daily scheduled task synchronises
    /// users from AD into Jellyfin. The manual sync button works regardless of this flag.
    /// </summary>
    public bool EnableScheduledSync { get; set; }

    /// <summary>
    /// Gets or sets the LDAP filter used to enumerate users during a sync. Unlike
    /// <see cref="UserFilter"/> this has no <c>{username}</c> placeholder; it should match
    /// every account that ought to exist in Jellyfin.
    /// </summary>
    public string SyncUserFilter { get; set; } = "(&(objectCategory=person)(objectClass=user))";

    /// <summary>
    /// Gets or sets a value indicating whether a sync deletes Jellyfin users that are
    /// disabled or no longer present in AD. When false (default) the users are disabled
    /// in Jellyfin instead of deleted, preserving their watch state and settings.
    /// </summary>
    public bool SyncDeletesRemovedUsers { get; set; }

    /// <summary>Gets or sets the user-policy template applied to provisioned users.</summary>
    public UserPolicyTemplate UserPolicy { get; set; } = new();
}
