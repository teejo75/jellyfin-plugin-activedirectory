using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.ActiveDirectory.Authentication;
using Jellyfin.Plugin.ActiveDirectory.Provisioning;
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
    /// Runs the configured user filter (with <c>{username}</c> replaced by <c>*</c>) against
    /// the search base and returns a sample of matched users, so the admin can validate the
    /// base DN and filter.
    /// </summary>
    /// <returns>A sample of matched users.</returns>
    [HttpPost("TestUserSearch")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<TestUserSearchResult> TestUserSearch()
    {
        var cfg = Plugin.Instance?.Configuration;
        if (cfg is null || string.IsNullOrWhiteSpace(cfg.LdapHost) || string.IsNullOrWhiteSpace(cfg.SearchBase))
        {
            return Ok(new TestUserSearchResult(false, "LDAP host / search base is not configured.", 0, Array.Empty<AdUserDto>()));
        }

        const int Limit = 25;
        var filter = cfg.UserFilter.Replace("{username}", "*", StringComparison.Ordinal);
        try
        {
            var client = new LdapClient(cfg, _loggerFactory.CreateLogger<LdapClient>());
            var entries = client.SearchUsers(filter, Limit);
            var dtos = entries
                .Select(e => new AdUserDto(e.Username, e.DisplayName, e.DistinguishedName, e.IsDisabledInAd))
                .ToArray();
            var message = dtos.Length == 0
                ? "Search returned no users. Check the search base and user filter."
                : $"Showing {dtos.Length} user(s) (capped at {Limit}).";
            return Ok(new TestUserSearchResult(true, message, dtos.Length, dtos));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "AD: test user search failed.");
            return Ok(new TestUserSearchResult(false, $"{ex.GetType().Name}: {ex.Message}", 0, Array.Empty<AdUserDto>()));
        }
    }

    /// <summary>
    /// Runs a full user synchronisation immediately.
    /// </summary>
    /// <returns>The sync summary.</returns>
    [HttpPost("Sync")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<UserSyncResult>> Sync()
    {
        var service = new UserSyncService(_userManager, _loggerFactory);
        var result = await service.SyncAsync(null, CancellationToken.None).ConfigureAwait(false);
        return Ok(result);
    }

    /// <summary>
    /// Stores the bind password as an AES-GCM ciphertext, encrypted with a machine-bound key.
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
        var providerId = UserSyncService.ProviderId;
        var users = _userManager.Users
            .Where(u => string.Equals(u.AuthenticationProviderId, providerId, StringComparison.Ordinal))
            .ToList();

        var updated = 0;
        foreach (var user in users)
        {
            try
            {
                var existingIsAdmin = user.HasPermission(PermissionKind.IsAdministrator);
                var policy = UserPolicyMapper.Build(cfg.UserPolicy, existingIsAdmin, providerId);
                await _userManager.UpdatePolicyAsync(user.Id, policy).ConfigureAwait(false);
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
}
