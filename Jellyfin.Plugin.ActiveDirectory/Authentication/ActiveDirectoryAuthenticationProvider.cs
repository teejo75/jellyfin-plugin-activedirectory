using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.ActiveDirectory.Configuration;
using MediaBrowser.Controller.Authentication;
using MediaBrowser.Model.Users;
using Microsoft.Extensions.Logging;
using AuthenticationException = MediaBrowser.Controller.Authentication.AuthenticationException;

namespace Jellyfin.Plugin.ActiveDirectory.Authentication;

/// <summary>
/// Authenticates Jellyfin users against Active Directory via LDAP, with just-in-time
/// user provisioning.
/// </summary>
public sealed class ActiveDirectoryAuthenticationProvider : IAuthenticationProvider, IHasNewUserPolicy
{
    /// <summary>
    /// Stash for the most recent successful authentication on the current async flow,
    /// so <see cref="GetNewUserPolicy"/> can consult AD group membership when Jellyfin
    /// calls it to provision the new user.
    /// </summary>
    private static readonly AsyncLocal<LdapUserEntry?> _lastAuthEntry = new();

    private readonly ILogger<ActiveDirectoryAuthenticationProvider> _logger;
    private readonly ILoggerFactory _loggerFactory;

    /// <summary>
    /// Initializes a new instance of the <see cref="ActiveDirectoryAuthenticationProvider"/> class.
    /// </summary>
    /// <param name="logger">Logger.</param>
    /// <param name="loggerFactory">Logger factory used to construct sub-loggers.</param>
    public ActiveDirectoryAuthenticationProvider(
        ILogger<ActiveDirectoryAuthenticationProvider> logger,
        ILoggerFactory loggerFactory)
    {
        _logger = logger;
        _loggerFactory = loggerFactory;
    }

    /// <inheritdoc />
    public string Name => "Active Directory";

    /// <inheritdoc />
    public bool IsEnabled
    {
        get
        {
            var cfg = Plugin.Instance?.Configuration;
            return cfg is not null && !string.IsNullOrWhiteSpace(cfg.LdapHost);
        }
    }

    /// <inheritdoc />
    public Task<ProviderAuthenticationResult> Authenticate(string username, string password)
    {
        var cfg = Plugin.Instance?.Configuration;
        if (cfg is null || string.IsNullOrWhiteSpace(cfg.LdapHost))
        {
            throw new AuthenticationException("Active Directory plugin is not configured.");
        }

        var client = new LdapClient(cfg, _loggerFactory.CreateLogger<LdapClient>());
        var entry = client.AuthenticateUser(username, password);
        if (entry is null)
        {
            // Surface as authentication failure rather than a transient error.
            throw new AuthenticationException("Invalid username or password.");
        }

        _lastAuthEntry.Value = entry;
        _logger.LogInformation("AD: authenticated '{User}' ({Dn})", entry.Username, entry.DistinguishedName);

        return Task.FromResult(new ProviderAuthenticationResult
        {
            Username = entry.Username,
            DisplayName = entry.DisplayName,
        });
    }

    /// <inheritdoc />
    public bool HasPassword(User user) => true;

    /// <inheritdoc />
    public Task ChangePassword(User user, string newPassword)
    {
        throw new NotSupportedException(
            "Password changes for Active Directory accounts must be made in AD, not Jellyfin.");
    }

    /// <inheritdoc />
    public UserPolicy GetNewUserPolicy()
    {
        var cfg = Plugin.Instance?.Configuration ?? new PluginConfiguration();
        var t = cfg.UserPolicy;
        var entry = _lastAuthEntry.Value;

        var isAdmin = entry is not null
            && !string.IsNullOrWhiteSpace(cfg.AdminGroupDn)
            && CheckAdminGroup(cfg, entry);

        var policy = new UserPolicy
        {
            IsAdministrator = isAdmin,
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
            AuthenticationProviderId = GetType().FullName ?? nameof(ActiveDirectoryAuthenticationProvider),
            PasswordResetProviderId = string.Empty,
        };

        return policy;
    }

    private bool CheckAdminGroup(PluginConfiguration cfg, LdapUserEntry entry)
    {
        // Fast path: direct memberOf scan that came back with the user entry.
        if (entry.MemberOf.Any(dn =>
                string.Equals(dn, cfg.AdminGroupDn, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        if (!cfg.UseNestedGroupsForAdmin)
        {
            return false;
        }

        // Slow path: transitive check via LDAP_MATCHING_RULE_IN_CHAIN.
        var client = new LdapClient(cfg, _loggerFactory.CreateLogger<LdapClient>());
        return client.IsUserInAdminGroup(entry.DistinguishedName);
    }

    private static Guid[] ParseGuidArray(string[] input)
    {
        if (input is null || input.Length == 0)
        {
            return Array.Empty<Guid>();
        }

        var result = new System.Collections.Generic.List<Guid>(input.Length);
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
