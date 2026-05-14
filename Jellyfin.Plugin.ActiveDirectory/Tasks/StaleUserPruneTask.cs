using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.ActiveDirectory.Authentication;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.ActiveDirectory.Tasks;

/// <summary>
/// Removes Jellyfin users provisioned by this plugin whose backing AD account no longer
/// exists under the configured search base. Disabled by default; enable from the plugin
/// configuration page.
/// </summary>
public sealed class StaleUserPruneTask : IScheduledTask
{
    private readonly IUserManager _userManager;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<StaleUserPruneTask> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="StaleUserPruneTask"/> class.
    /// </summary>
    /// <param name="userManager">User manager.</param>
    /// <param name="loggerFactory">Logger factory.</param>
    public StaleUserPruneTask(IUserManager userManager, ILoggerFactory loggerFactory)
    {
        _userManager = userManager;
        _loggerFactory = loggerFactory;
        _logger = loggerFactory.CreateLogger<StaleUserPruneTask>();
    }

    /// <inheritdoc />
    public string Name => "Prune stale Active Directory users";

    /// <inheritdoc />
    public string Key => "ActiveDirectory.StaleUserPrune";

    /// <inheritdoc />
    public string Description =>
        "Removes Jellyfin users provisioned by the Active Directory plugin that no longer " +
        "have a matching account under the configured search base. Must be enabled in " +
        "the plugin configuration.";

    /// <inheritdoc />
    public string Category => "Active Directory";

    /// <inheritdoc />
    public async Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        var cfg = Plugin.Instance?.Configuration;
        if (cfg is null || !cfg.EnableStaleUserPruning)
        {
            _logger.LogInformation("Stale user prune is disabled in plugin configuration; skipping.");
            progress.Report(100);
            return;
        }

        if (string.IsNullOrWhiteSpace(cfg.LdapHost) || string.IsNullOrWhiteSpace(cfg.SearchBase))
        {
            _logger.LogWarning("AD plugin is not fully configured; aborting prune to avoid mass deletion.");
            progress.Report(100);
            return;
        }

        HashSet<string> liveUsers;
        try
        {
            var client = new LdapClient(cfg, _loggerFactory.CreateLogger<LdapClient>());
            liveUsers = client.ListAllUsernames();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "AD prune: directory enumeration failed; skipping to avoid mass deletion.");
            return;
        }

        if (liveUsers.Count == 0)
        {
            _logger.LogWarning(
                "AD prune: directory returned zero users for search base '{SearchBase}'. " +
                "Skipping to avoid mass deletion.",
                cfg.SearchBase);
            return;
        }

        var providerId = typeof(ActiveDirectoryAuthenticationProvider).FullName!;
        var managed = _userManager.Users
            .Where(u => string.Equals(u.AuthenticationProviderId, providerId, StringComparison.Ordinal))
            .ToList();

        if (managed.Count == 0)
        {
            _logger.LogInformation("AD prune: no Jellyfin users are owned by this plugin; nothing to do.");
            progress.Report(100);
            return;
        }

        var total = managed.Count;
        var processed = 0;
        var removed = 0;

        foreach (var user in managed)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!liveUsers.Contains(user.Username))
            {
                _logger.LogInformation(
                    "AD prune: removing Jellyfin user '{User}' ({Id}) — no longer present in AD.",
                    user.Username,
                    user.Id);
                try
                {
                    await _userManager.DeleteUserAsync(user.Id).ConfigureAwait(false);
                    removed++;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "AD prune: failed to delete user '{User}'.", user.Username);
                }
            }

            processed++;
            progress.Report(100.0 * processed / total);
        }

        _logger.LogInformation(
            "AD prune complete: {Removed} removed of {Total} plugin-owned users.",
            removed,
            total);
    }

    /// <inheritdoc />
    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
    {
        // Run every 30 days.
        return
        [
            new TaskTriggerInfo
            {
                Type = TaskTriggerInfoType.IntervalTrigger,
                IntervalTicks = TimeSpan.FromDays(30).Ticks,
            }
        ];
    }
}
