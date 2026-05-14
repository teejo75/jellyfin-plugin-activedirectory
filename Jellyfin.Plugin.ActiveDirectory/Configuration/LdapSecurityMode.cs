namespace Jellyfin.Plugin.ActiveDirectory.Configuration;

/// <summary>
/// LDAP transport security mode.
/// </summary>
public enum LdapSecurityMode
{
    /// <summary>Plain LDAP on port 389. No encryption.</summary>
    None,

    /// <summary>StartTLS upgrade on port 389.</summary>
    StartTls,

    /// <summary>LDAPS on port 636.</summary>
    Ldaps,
}
