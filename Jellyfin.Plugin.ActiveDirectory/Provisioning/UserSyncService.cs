using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.ActiveDirectory.Authentication;
using Jellyfin.Plugin.ActiveDirectory.Configuration;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.ActiveDirectory.Provisioning;

/// <summary>
/// Synchronises users from Active Directory into Jellyfin: creates accounts for active AD
/// users, and disables or deletes plugin-owned Jellyfin users that have been disabled or
/// removed in AD.
/// </summary>
public sealed class UserSyncService
{
    private readonly IUserManager _userManager;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="UserSyncService"/> class.
    /// </summary>
    /// <param name="userManager">User manager.</param>
    /// <param name="loggerFactory">Logger factory.</param>
    public UserSyncService(IUserManager userManager, ILoggerFactory loggerFactory)
    {
        _userManager = userManager;
        _loggerFactory = loggerFactory;
        _logger = loggerFactory.CreateLogger<UserSyncService>();
    }

    /// <summary>
    /// Gets the provider id stamped on plugin-owned Jellyfin users.
    /// </summary>
    public static string ProviderId => typeof(ActiveDirectoryAuthenticationProvider).FullName!;

    /// <summary>
    /// Runs a full synchronisation.
    /// </summary>
    /// <param name="progress">Optional progress reporter (0-100).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A summary of what changed.</returns>
    public async Task<UserSyncResult> SyncAsync(IProgress<double>? progress, CancellationToken cancellationToken)
    {
        var result = new UserSyncResult();
        var cfg = Plugin.Instance?.Configuration;
        if (cfg is null || string.IsNullOrWhiteSpace(cfg.LdapHost) || string.IsNullOrWhiteSpace(cfg.SearchBase))
        {
            _logger.LogWarning("AD sync: plugin is not fully configured; aborting.");
            progress?.Report(100);
            return result;
        }

        IReadOnlyList<LdapUserEntry> adUsers;
        try
        {
            var client = new LdapClient(cfg, _loggerFactory.CreateLogger<LdapClient>());
            adUsers = client.SearchUsers(cfg.SyncUserFilter);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "AD sync: directory enumeration failed; aborting to avoid mass changes.");
            progress?.Report(100);
            return result;
        }

        // Active = present in AD and not flagged disabled.
        var activeByName = adUsers
            .Where(u => !u.IsDisabledInAd && !string.IsNullOrWhiteSpace(u.Username))
            .GroupBy(u => u.Username, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        _logger.LogInformation(
            "AD sync: directory returned {Total} entries ({Active} active) under '{SearchBase}'.",
            adUsers.Count,
            activeByName.Count,
            cfg.SearchBase);

        if (adUsers.Count == 0)
        {
            _logger.LogWarning("AD sync: directory returned zero entries; aborting to avoid mass changes.");
            progress?.Report(100);
            return result;
        }

        // Index existing Jellyfin users owned by this plugin.
        var jellyfinByName = _userManager.Users
            .Where(u => string.Equals(u.AuthenticationProviderId, ProviderId, StringComparison.Ordinal))
            .GroupBy(u => u.Username, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        // 1. Create / re-enable active AD users.
        var processed = 0;
        foreach (var (name, entry) in activeByName)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                if (jellyfinByName.TryGetValue(name, out var existing))
                {
                    if (existing.HasPermission(PermissionKind.IsDisabled))
                    {
                        existing.SetPermission(PermissionKind.IsDisabled, false);
                        await _userManager.UpdateUserAsync(existing).ConfigureAwait(false);
                        result.Reenabled++;
                        _logger.LogInformation("AD sync: re-enabled '{User}' (active again in AD).", name);
                    }
                }
                else
                {
                    await CreateUserAsync(cfg, entry).ConfigureAwait(false);
                    result.Created++;
                    _logger.LogInformation("AD sync: created Jellyfin user '{User}'.", name);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "AD sync: failed to provision '{User}'.", name);
            }

            processed++;
            progress?.Report(50.0 * processed / activeByName.Count);
        }

        // 2. Disable / delete plugin-owned Jellyfin users not active in AD.
        var jfUsers = jellyfinByName.Values.ToList();
        processed = 0;
        foreach (var user in jfUsers)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!activeByName.ContainsKey(user.Username))
            {
                try
                {
                    if (cfg.SyncDeletesRemovedUsers)
                    {
                        await _userManager.DeleteUserAsync(user.Id).ConfigureAwait(false);
                        result.Deleted++;
                        _logger.LogInformation("AD sync: deleted '{User}' (gone/disabled in AD).", user.Username);
                    }
                    else if (!user.HasPermission(PermissionKind.IsDisabled))
                    {
                        user.SetPermission(PermissionKind.IsDisabled, true);
                        await _userManager.UpdateUserAsync(user).ConfigureAwait(false);
                        result.Disabled++;
                        _logger.LogInformation("AD sync: disabled '{User}' (gone/disabled in AD).", user.Username);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "AD sync: failed to disable/delete '{User}'.", user.Username);
                }
            }

            processed++;
            progress?.Report(50.0 + (50.0 * processed / Math.Max(1, jfUsers.Count)));
        }

        result.ActiveInAd = activeByName.Count;
        result.PluginOwnedUsers = jfUsers.Count;
        progress?.Report(100);

        _logger.LogInformation(
            "AD sync complete: created {Created}, re-enabled {Reenabled}, disabled {Disabled}, deleted {Deleted}.",
            result.Created,
            result.Reenabled,
            result.Disabled,
            result.Deleted);

        return result;
    }

    private async Task CreateUserAsync(PluginConfiguration cfg, LdapUserEntry entry)
    {
        var user = await _userManager.CreateUserAsync(entry.Username).ConfigureAwait(false);

        var isAdmin = !string.IsNullOrWhiteSpace(cfg.AdminGroupDn) && CheckAdminGroup(cfg, entry);
        var policy = UserPolicyMapper.Build(cfg.UserPolicy, isAdmin, ProviderId);
        await _userManager.UpdatePolicyAsync(user.Id, policy).ConfigureAwait(false);
    }

    private bool CheckAdminGroup(PluginConfiguration cfg, LdapUserEntry entry)
    {
        var client = new LdapClient(cfg, _loggerFactory.CreateLogger<LdapClient>());
        return client.IsUserInAdminGroup(entry.DistinguishedName);
    }
}
