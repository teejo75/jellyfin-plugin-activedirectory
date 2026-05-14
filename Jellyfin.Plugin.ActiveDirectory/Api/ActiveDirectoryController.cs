using System;
using System.Linq;
using System.Threading.Tasks;
using Jellyfin.Data;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.ActiveDirectory.Authentication;
using Jellyfin.Plugin.ActiveDirectory.Configuration;
using Jellyfin.Plugin.ActiveDirectory.Security;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.ActiveDirectory.Api;

/// <summary>
/// Plugin REST endpoints used by the admin config page.
/// </summary>
[ApiController]
[Authorize(Policy = "RequiresElevation")]
[Route("Plugins/ActiveDirectory")]
[Produces("application/json")]
public sealed class ActiveDirectoryController : ControllerBase
{
    private readonly IUserManager _userManager;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<ActiveDirectoryController> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ActiveDirectoryController"/> class.
    /// </summary>
    /// <param name="userManager">User manager.</param>
    /// <param name="loggerFactory">Logger factory.</param>
    public ActiveDirectoryController(IUserManager userManager, ILoggerFactory loggerFactory)
    {
        _userManager = userManager;
        _loggerFactory = loggerFactory;
        _logger = loggerFactory.CreateLogger<ActiveDirectoryController>();
    }

    /// <summary>
    /// Validates the current LDAP configuration by binding and running a single search.
    /// </summary>
    /// <returns>OK if the bind + search succeed; an error description otherwise.</returns>
    [HttpPost("TestConnection")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<TestConnectionResult> TestConnection()
    {
        var cfg = Plugin.Instance?.Configuration;
        if (cfg is null || string.IsNullOrWhiteSpace(cfg.LdapHost))
        {
            return Ok(new TestConnectionResult(false, "LDAP host is not configured."));
        }

        var client = new LdapClient(cfg, _loggerFactory.CreateLogger<LdapClient>());
        var status = client.TestConnection();
        var ok = string.Equals(status, "OK", StringComparison.Ordinal);
        return Ok(new TestConnectionResult(ok, status));
    }

    /// <summary>
    /// Stores the bind password as a DPAPI/AES-GCM ciphertext, encrypted with a machine-bound key.
    /// </summary>
    /// <param name="body">Plaintext password.</param>
    /// <returns>No content on success.</returns>
    [HttpPost("BindPassword")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public ActionResult SetBindPassword([FromBody] SetBindPasswordRequest body)
    {
        ArgumentNullException.ThrowIfNull(body);
        var plugin = Plugin.Instance!;
        plugin.Configuration.BindPassword = ConfigEncryption.Protect(body.Password ?? string.Empty);
        plugin.SaveConfiguration();
        _logger.LogInformation("AD: bind password updated.");
        return NoContent();
    }

    /// <summary>
    /// Applies the current user-policy template to every Jellyfin user owned by this plugin.
    /// Existing <c>IsAdministrator</c> values are preserved (the AD group membership is not
    /// re-evaluated here — that happens on each login).
    /// </summary>
    /// <returns>The number of users updated.</returns>
    [HttpPost("ApplyPolicyToExistingUsers")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<ApplyPolicyResult>> ApplyPolicyToExistingUsers()
    {
        var cfg = Plugin.Instance!.Configuration;
        var providerId = typeof(ActiveDirectoryAuthenticationProvider).FullName!;
        var users = _userManager.Users
            .Where(u => string.Equals(u.AuthenticationProviderId, providerId, StringComparison.Ordinal))
            .ToList();

        var updated = 0;
        foreach (var user in users)
        {
            try
            {
                var existingIsAdmin = user.HasPermission(PermissionKind.IsAdministrator);
                var template = BuildPolicyFromTemplate(cfg.UserPolicy);
                template.IsAdministrator = existingIsAdmin;
                template.AuthenticationProviderId = providerId;
                await _userManager.UpdatePolicyAsync(user.Id, template).ConfigureAwait(false);
                updated++;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "AD: failed to update policy for user '{User}'", user.Username);
            }
        }

        _logger.LogInformation("AD: applied policy template to {Count} plugin-owned users.", updated);
        return Ok(new ApplyPolicyResult(updated, users.Count));
    }

    private static UserPolicy BuildPolicyFromTemplate(UserPolicyTemplate t)
    {
        return new UserPolicy
        {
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
            PasswordResetProviderId = string.Empty,
        };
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
