using System;
using System.Collections.Generic;

namespace Jellyfin.Plugin.ActiveDirectory.Authentication;

/// <summary>
/// Minimal projection of an LDAP user entry used by the auth provider.
/// </summary>
public sealed class LdapUserEntry
{
    /// <summary>Gets or sets the user's distinguished name.</summary>
    public required string DistinguishedName { get; set; }

    /// <summary>Gets or sets the canonical username (e.g. sAMAccountName).</summary>
    public required string Username { get; set; }

    /// <summary>Gets or sets the user's display name, if available.</summary>
    public string? DisplayName { get; set; }

    /// <summary>Gets or sets the user's group memberships as DN strings.</summary>
    public IReadOnlyList<string> MemberOf { get; set; } = Array.Empty<string>();

    /// <summary>
    /// Gets or sets the raw <c>userAccountControl</c> value, or 0 if it was not requested.
    /// </summary>
    public int UserAccountControl { get; set; }

    /// <summary>
    /// Gets a value indicating whether the account is disabled in AD
    /// (the <c>ACCOUNTDISABLE</c> bit, 0x2, of <see cref="UserAccountControl"/>).
    /// </summary>
    public bool IsDisabledInAd => (UserAccountControl & 0x2) != 0;
}
