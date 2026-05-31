using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.ActiveDirectory.Provisioning;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.ActiveDirectory.Tasks;

/// <summary>
/// Daily scheduled task that synchronises users from Active Directory into Jellyfin.
/// Gated by the <c>EnableScheduledSync</c> configuration flag; the manual sync button in
/// the plugin configuration runs the same logic regardless of this flag.
/// </summary>
public sealed class UserSyncTask : IScheduledTask
{
    private readonly IUserManager _userManager;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<UserSyncTask> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="UserSyncTask"/> class.
    /// </summary>
    /// <param name="userManager">User manager.</param>
    /// <param name="loggerFactory">Logger factory.</param>
    public UserSyncTask(IUserManager userManager, ILoggerFactory loggerFactory)
    {
        _userManager = userManager;
        _loggerFactory = loggerFactory;
        _logger = loggerFactory.CreateLogger<UserSyncTask>();
    }

    /// <inheritdoc />
    public string Name => "Synchronise Active Directory users";

    /// <inheritdoc />
    public string Key => "ActiveDirectory.UserSync";

    /// <inheritdoc />
    public string Description =>
        "Creates Jellyfin accounts for active Active Directory users and disables or " +
        "removes Jellyfin users that are disabled or no longer present in AD. Runs daily " +
        "when enabled in the plugin configuration; can also be triggered manually here or " +
        "from the plugin settings page.";

    /// <inheritdoc />
    public string Category => "Active Directory";

    /// <inheritdoc />
    public async Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        var cfg = Plugin.Instance?.Configuration;
        if (cfg is null || !cfg.EnableScheduledSync)
        {
            _logger.LogInformation("AD sync (scheduled) is disabled in plugin configuration; skipping.");
            progress.Report(100);
            return;
        }

        var service = new UserSyncService(_userManager, _loggerFactory);
        await service.SyncAsync(progress, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
    {
        // Run once a day at 03:30.
        return
        [
            new TaskTriggerInfo
            {
                Type = TaskTriggerInfoType.DailyTrigger,
                TimeOfDayTicks = TimeSpan.FromHours(3.5).Ticks,
            }
        ];
    }
}
