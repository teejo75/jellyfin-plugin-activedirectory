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
    /// Gets or sets the bind password. Stored plaintext in the plugin config XML;
    /// the config directory should be ACL-restricted to the service account.
    /// </summary>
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
    /// Gets or sets a value indicating whether the scheduled task should prune Jellyfin
    /// users that no longer exist in AD.
    /// </summary>
    public bool EnableStaleUserPruning { get; set; }

    /// <summary>Gets or sets the user-policy template applied to JIT-provisioned users.</summary>
    public UserPolicyTemplate UserPolicy { get; set; } = new();
}
