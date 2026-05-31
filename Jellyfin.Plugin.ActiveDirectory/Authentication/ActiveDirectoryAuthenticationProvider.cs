using System;
using System.Linq;
using System.Threading.Tasks;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.ActiveDirectory.Configuration;
using Jellyfin.Plugin.ActiveDirectory.Provisioning;
using MediaBrowser.Common;
using MediaBrowser.Controller.Authentication;
using MediaBrowser.Controller.Library;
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
    private static readonly System.Threading.AsyncLocal<LdapUserEntry?> _lastAuthEntry = new();

    private readonly ILogger<ActiveDirectoryAuthenticationProvider> _logger;
    private readonly ILoggerFactory _loggerFactory;
    private readonly IApplicationHost _applicationHost;

    /// <summary>
    /// Initializes a new instance of the <see cref="ActiveDirectoryAuthenticationProvider"/> class.
    /// </summary>
    /// <param name="logger">Logger.</param>
    /// <param name="loggerFactory">Logger factory used to construct sub-loggers.</param>
    /// <param name="applicationHost">
    /// Application host. Used to resolve <see cref="IUserManager"/> lazily; injecting it
    /// directly would create a DI cycle because the user manager itself depends on the
    /// set of authentication providers.
    /// </param>
    public ActiveDirectoryAuthenticationProvider(
        ILogger<ActiveDirectoryAuthenticationProvider> logger,
        ILoggerFactory loggerFactory,
        IApplicationHost applicationHost)
    {
        _logger = logger;
        _loggerFactory = loggerFactory;
        _applicationHost = applicationHost;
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
    public async Task<ProviderAuthenticationResult> Authenticate(string username, string password)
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

        // Just-in-time provisioning: create the Jellyfin user now if it doesn't exist.
        // Without this, UserManager.AuthenticateUser sees a null user after a successful
        // external authentication and rejects the login. Jellyfin applies the policy from
        // GetNewUserPolicy() once it finds the user we create here.
        if (cfg.EnableJitProvisioning)
        {
            await EnsureJellyfinUserAsync(entry.Username).ConfigureAwait(false);
        }

        return new ProviderAuthenticationResult
        {
            Username = entry.Username,
            DisplayName = entry.DisplayName,
        };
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
        var entry = _lastAuthEntry.Value;

        var isAdmin = entry is not null
            && !string.IsNullOrWhiteSpace(cfg.AdminGroupDn)
            && CheckAdminGroup(cfg, entry);

        return UserPolicyMapper.Build(cfg.UserPolicy, isAdmin, GetType().FullName!);
    }

    private async Task EnsureJellyfinUserAsync(string username)
    {
        var userManager = _applicationHost.Resolve<IUserManager>();
        if (userManager is null)
        {
            _logger.LogWarning("AD: could not resolve IUserManager; skipping JIT provisioning.");
            return;
        }

        var exists = userManager.Users
            .Any(u => string.Equals(u.Username, username, StringComparison.OrdinalIgnoreCase));
        if (exists)
        {
            return;
        }

        try
        {
            await userManager.CreateUserAsync(username).ConfigureAwait(false);
            _logger.LogInformation("AD: JIT-provisioned Jellyfin user '{User}'.", username);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "AD: JIT provisioning failed for '{User}'.", username);
        }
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
}
