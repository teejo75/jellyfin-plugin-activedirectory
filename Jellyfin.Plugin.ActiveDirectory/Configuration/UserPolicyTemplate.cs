using System;

namespace Jellyfin.Plugin.ActiveDirectory.Configuration;

/// <summary>
/// Default <c>UserPolicy</c> fields applied when a new Jellyfin user is created via
/// just-in-time provisioning. Mirrors the most relevant fields of
/// <see cref="MediaBrowser.Model.Users.UserPolicy"/>.
/// </summary>
public class UserPolicyTemplate
{
    /// <summary>Gets or sets a value indicating whether Live TV access is granted.</summary>
    public bool EnableLiveTvAccess { get; set; }

    /// <summary>Gets or sets a value indicating whether Live TV management is granted.</summary>
    public bool EnableLiveTvManagement { get; set; }

    /// <summary>Gets or sets a value indicating whether media playback is allowed.</summary>
    public bool EnableMediaPlayback { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether audio transcoding is allowed.</summary>
    public bool EnableAudioPlaybackTranscoding { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether video transcoding is allowed.</summary>
    public bool EnableVideoPlaybackTranscoding { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether remuxing is allowed.</summary>
    public bool EnablePlaybackRemuxing { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether the user can delete content.</summary>
    public bool EnableContentDeletion { get; set; }

    /// <summary>Gets or sets a value indicating whether the user can download content.</summary>
    public bool EnableContentDownloading { get; set; }

    /// <summary>Gets or sets a value indicating whether sync transcoding is allowed.</summary>
    public bool EnableSyncTranscoding { get; set; }

    /// <summary>Gets or sets a value indicating whether media conversion is allowed.</summary>
    public bool EnableMediaConversion { get; set; }

    /// <summary>Gets or sets a value indicating whether remote (off-LAN) access is allowed.</summary>
    public bool EnableRemoteAccess { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether the user can remote-control other users.</summary>
    public bool EnableRemoteControlOfOtherUsers { get; set; }

    /// <summary>Gets or sets a value indicating whether shared device control is allowed.</summary>
    public bool EnableSharedDeviceControl { get; set; }

    /// <summary>Gets or sets a value indicating whether user preference editing is allowed.</summary>
    public bool EnableUserPreferenceAccess { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether collection management is allowed.</summary>
    public bool EnableCollectionManagement { get; set; }

    /// <summary>Gets or sets a value indicating whether subtitle management is allowed.</summary>
    public bool EnableSubtitleManagement { get; set; }

    /// <summary>Gets or sets a value indicating whether lyric management is allowed.</summary>
    public bool EnableLyricManagement { get; set; }

    /// <summary>Gets or sets the max concurrent sessions per user; 0 = unlimited.</summary>
    public int MaxActiveSessions { get; set; }

    /// <summary>Gets or sets the remote bitrate limit in bps; 0 = unlimited.</summary>
    public int RemoteClientBitrateLimit { get; set; }

    /// <summary>Gets or sets a value indicating whether the user can access all libraries.</summary>
    public bool EnableAllFolders { get; set; }

    /// <summary>Gets or sets the explicit library allowlist (used when <see cref="EnableAllFolders"/> is false).</summary>
#pragma warning disable CA1819 // Properties should not return arrays — required by XML serializer round-trip.
    public string[] EnabledFolders { get; set; } = Array.Empty<string>();

    /// <summary>Gets or sets a value indicating whether the user can access all channels.</summary>
    public bool EnableAllChannels { get; set; }

    /// <summary>Gets or sets the explicit channel allowlist.</summary>
    public string[] EnabledChannels { get; set; } = Array.Empty<string>();

    /// <summary>Gets or sets a value indicating whether the user can use any device.</summary>
    public bool EnableAllDevices { get; set; } = true;

    /// <summary>Gets or sets the explicit device allowlist.</summary>
    public string[] EnabledDevices { get; set; } = Array.Empty<string>();
#pragma warning restore CA1819
}
