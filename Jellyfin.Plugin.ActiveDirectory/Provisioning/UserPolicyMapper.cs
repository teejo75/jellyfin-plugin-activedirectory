using System;
using System.Collections.Generic;
using Jellyfin.Plugin.ActiveDirectory.Configuration;
using MediaBrowser.Model.Users;

namespace Jellyfin.Plugin.ActiveDirectory.Provisioning;

/// <summary>
/// Builds a Jellyfin <see cref="UserPolicy"/> from the plugin's
/// <see cref="UserPolicyTemplate"/>. Shared by the auth provider, the sync service and
/// the admin "apply policy" endpoint so the mapping lives in one place.
/// </summary>
public static class UserPolicyMapper
{
    /// <summary>
    /// Maps the configured template to a full <see cref="UserPolicy"/>.
    /// </summary>
    /// <param name="t">The plugin policy template.</param>
    /// <param name="isAdministrator">Whether the resulting policy grants admin.</param>
    /// <param name="authenticationProviderId">The auth provider id to stamp on the policy.</param>
    /// <returns>A populated policy.</returns>
    public static UserPolicy Build(UserPolicyTemplate t, bool isAdministrator, string authenticationProviderId)
    {
        ArgumentNullException.ThrowIfNull(t);

        return new UserPolicy
        {
            IsAdministrator = isAdministrator,
            IsHidden = false,
            IsDisabled = false,
            EnableUserPreferenceAccess = t.EnableUserPreferenceAccess,
            EnableRemoteControlOfOtherUsers = t.EnableRemoteControlOfOtherUsers,
            EnableSharedDeviceControl = t.EnableSharedDeviceControl,
            EnableRemoteAccess = t.EnableRemoteAccess,
            EnableLiveTvManagement = t.EnableLiveTvManagement,
            EnableLiveTvAccess = t.EnableLiveTvAccess,
            EnableMediaPlayback = t.EnableMediaPlayback,
            EnableAudioPlaybackTranscoding = t.EnableAudioPlaybackTranscoding,
            EnableVideoPlaybackTranscoding = t.EnableVideoPlaybackTranscoding,
            EnablePlaybackRemuxing = t.EnablePlaybackRemuxing,
            EnableContentDeletion = t.EnableContentDeletion,
            EnableContentDownloading = t.EnableContentDownloading,
            EnableSyncTranscoding = t.EnableSyncTranscoding,
            EnableMediaConversion = t.EnableMediaConversion,
            EnableCollectionManagement = t.EnableCollectionManagement,
            EnableSubtitleManagement = t.EnableSubtitleManagement,
            EnableLyricManagement = t.EnableLyricManagement,
            EnableAllDevices = t.EnableAllDevices,
            EnabledDevices = t.EnabledDevices,
            EnableAllChannels = t.EnableAllChannels,
            EnabledChannels = ParseGuidArray(t.EnabledChannels),
            EnableAllFolders = t.EnableAllFolders,
            EnabledFolders = ParseGuidArray(t.EnabledFolders),
            MaxActiveSessions = t.MaxActiveSessions,
            RemoteClientBitrateLimit = t.RemoteClientBitrateLimit,
            EnableContentDeletionFromFolders = Array.Empty<string>(),
            BlockedTags = Array.Empty<string>(),
            AllowedTags = Array.Empty<string>(),
            AuthenticationProviderId = authenticationProviderId,
            PasswordResetProviderId = string.Empty,
        };
    }

    /// <summary>Parses a string array of GUIDs, skipping any that fail to parse.</summary>
    /// <param name="input">The raw string values.</param>
    /// <returns>The parsed GUIDs.</returns>
    public static Guid[] ParseGuidArray(string[] input)
    {
        if (input is null || input.Length == 0)
        {
            return Array.Empty<Guid>();
        }

        var result = new List<Guid>(input.Length);
        foreach (var raw in input)
        {
            if (Guid.TryParse(raw, out var g))
            {
                result.Add(g);
            }
        }

        return result.ToArray();
    }
}
