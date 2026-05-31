namespace Jellyfin.Plugin.ActiveDirectory.Provisioning;

/// <summary>
/// Summary of a user synchronisation run.
/// </summary>
public sealed class UserSyncResult
{
    /// <summary>Gets or sets the number of Jellyfin users created.</summary>
    public int Created { get; set; }

    /// <summary>Gets or sets the number of previously-disabled users re-enabled.</summary>
    public int Reenabled { get; set; }

    /// <summary>Gets or sets the number of users disabled.</summary>
    public int Disabled { get; set; }

    /// <summary>Gets or sets the number of users deleted.</summary>
    public int Deleted { get; set; }

    /// <summary>Gets or sets the count of active users found in AD.</summary>
    public int ActiveInAd { get; set; }

    /// <summary>Gets or sets the count of plugin-owned Jellyfin users seen.</summary>
    public int PluginOwnedUsers { get; set; }
}
