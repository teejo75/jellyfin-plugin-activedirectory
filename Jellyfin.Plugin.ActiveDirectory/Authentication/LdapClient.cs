using System;
using System.Collections.Generic;
using System.DirectoryServices.Protocols;
using System.Linq;
using System.Net;
using Jellyfin.Plugin.ActiveDirectory.Configuration;
using Jellyfin.Plugin.ActiveDirectory.Security;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.ActiveDirectory.Authentication;

/// <summary>
/// Thin wrapper around <see cref="LdapConnection"/> that performs the search-then-bind
/// authentication pattern against Active Directory.
/// </summary>
public sealed class LdapClient
{
    private readonly PluginConfiguration _config;
    private readonly ILogger<LdapClient> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="LdapClient"/> class.
    /// </summary>
    /// <param name="config">Plugin configuration snapshot.</param>
    /// <param name="logger">Logger.</param>
    public LdapClient(PluginConfiguration config, ILogger<LdapClient> logger)
    {
        _config = config;
        _logger = logger;
    }

    /// <summary>
    /// Resolves an AD user by username using the configured service bind, then attempts
    /// to bind as that user with the supplied password.
    /// </summary>
    /// <param name="username">The supplied username.</param>
    /// <param name="password">The supplied password.</param>
    /// <returns>The user's directory entry if authentication succeeded; null otherwise.</returns>
    public LdapUserEntry? AuthenticateUser(string username, string password)
    {
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(password))
        {
            return null;
        }

        try
        {
            using var searchConnection = OpenConnection();
            BindServiceAccount(searchConnection);

            var entry = FindUser(searchConnection, username);
            if (entry is null)
            {
                _logger.LogInformation("AD: user '{User}' not found in directory", username);
                return null;
            }

            // Re-bind as the user with their password.
            using var authConnection = OpenConnection();
            authConnection.AuthType = AuthType.Basic;
            try
            {
                authConnection.Bind(new NetworkCredential(entry.DistinguishedName, password));
            }
            catch (LdapException ex)
            {
                _logger.LogInformation(
                    "AD: bind as '{Dn}' failed (LDAP code {Code}, {Message})",
                    entry.DistinguishedName,
                    ex.ErrorCode,
                    ex.Message);
                return null;
            }

            return entry;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "AD: authentication call failed for '{User}'", username);
            return null;
        }
    }

    /// <summary>
    /// Attempts a bind with the configured service account and a single search.
    /// </summary>
    /// <returns>A short status string; "OK" on success, an error description otherwise.</returns>
    public string TestConnection()
    {
        try
        {
            using var conn = OpenConnection();
            BindServiceAccount(conn);
            var probe = new SearchRequest(
                _config.SearchBase,
                "(objectClass=*)",
                SearchScope.Base,
                "distinguishedName");
            _ = conn.SendRequest(probe);
            return "OK";
        }
        catch (LdapException ex)
        {
            return $"LDAP error {ex.ErrorCode}: {ex.Message}";
        }
        catch (Exception ex)
        {
            return $"{ex.GetType().Name}: {ex.Message}";
        }
    }

    /// <summary>
    /// Checks whether the given user is a member of the configured admin group, optionally
    /// walking nested group memberships using the AD-specific LDAP matching rule
    /// <c>LDAP_MATCHING_RULE_IN_CHAIN</c> (OID 1.2.840.113556.1.4.1941).
    /// </summary>
    /// <param name="userDn">The user's distinguished name.</param>
    /// <returns>True if the user is in the admin group (directly or transitively).</returns>
    public bool IsUserInAdminGroup(string userDn)
    {
        if (string.IsNullOrWhiteSpace(_config.AdminGroupDn) || string.IsNullOrWhiteSpace(userDn))
        {
            return false;
        }

        try
        {
            using var conn = OpenConnection();
            BindServiceAccount(conn);

            // Direct memberOf check.
            if (!_config.UseNestedGroupsForAdmin)
            {
                var direct = new SearchRequest(
                    userDn,
                    "(objectClass=*)",
                    SearchScope.Base,
                    "memberOf");
                var directResp = (SearchResponse)conn.SendRequest(direct);
                if (directResp.Entries.Count == 0)
                {
                    return false;
                }

                var entry = directResp.Entries[0];
                var memberOf = entry.Attributes["memberOf"];
                if (memberOf is null)
                {
                    return false;
                }

                for (var i = 0; i < memberOf.Count; i++)
                {
                    if (memberOf[i] is string dn
                        && string.Equals(dn, _config.AdminGroupDn, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }

                return false;
            }

            // Nested check via the AD-specific matching rule. Returns the user entry
            // iff it is a transitive member of AdminGroupDn.
            var filter = $"(&(objectClass=user)(memberOf:1.2.840.113556.1.4.1941:={EscapeLdapFilter(_config.AdminGroupDn)}))";
            var request = new SearchRequest(
                userDn,
                filter,
                SearchScope.Base,
                "distinguishedName");
            var response = (SearchResponse)conn.SendRequest(request);
            return response.Entries.Count > 0;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "AD: admin-group membership check failed for '{Dn}'", userDn);
            return false;
        }
    }

    /// <summary>
    /// Enumerates users under the search base matching the given filter, reading the
    /// username, display name and <c>userAccountControl</c> attributes.
    /// </summary>
    /// <param name="filter">The LDAP filter (no <c>{username}</c> placeholder).</param>
    /// <param name="sizeLimit">
    /// When greater than zero, a single search bounded to this many entries is performed
    /// (used by the "test user search" preview). When zero, every matching entry is
    /// returned using paged results (used by sync).
    /// </param>
    /// <returns>The matched user entries.</returns>
    public IReadOnlyList<LdapUserEntry> SearchUsers(string filter, int sizeLimit = 0)
    {
        var result = new List<LdapUserEntry>();
        using var conn = OpenConnection();
        BindServiceAccount(conn);

        var attrs = new[]
        {
            _config.UsernameAttribute,
            _config.DisplayNameAttribute,
            "distinguishedName",
            "userAccountControl",
        };

        if (sizeLimit > 0)
        {
            var request = new SearchRequest(_config.SearchBase, filter, SearchScope.Subtree, attrs)
            {
                SizeLimit = sizeLimit,
            };
            try
            {
                var response = (SearchResponse)conn.SendRequest(request);
                foreach (SearchResultEntry entry in response.Entries)
                {
                    result.Add(MapEntry(entry));
                }
            }
            catch (DirectoryOperationException ex) when (ex.Response?.ResultCode == ResultCode.SizeLimitExceeded)
            {
                if (ex.Response is SearchResponse sr)
                {
                    foreach (SearchResultEntry entry in sr.Entries)
                    {
                        result.Add(MapEntry(entry));
                    }
                }
            }

            return result;
        }

        // Paged enumeration for the full sync — AD caps a single search at MaxPageSize
        // (1000 by default), so we must page through the result set.
        var pageControl = new PageResultRequestControl(500);
        var searchRequest = new SearchRequest(_config.SearchBase, filter, SearchScope.Subtree, attrs);
        searchRequest.Controls.Add(pageControl);

        while (true)
        {
            var response = (SearchResponse)conn.SendRequest(searchRequest);
            foreach (SearchResultEntry entry in response.Entries)
            {
                result.Add(MapEntry(entry));
            }

            var pageResponse = response.Controls
                .OfType<PageResultResponseControl>()
                .FirstOrDefault();
            if (pageResponse is null || pageResponse.Cookie.Length == 0)
            {
                break;
            }

            pageControl.Cookie = pageResponse.Cookie;
        }

        return result;
    }

    private LdapUserEntry MapEntry(SearchResultEntry entry)
    {
        var uacRaw = GetAttr(entry, "userAccountControl");
        _ = int.TryParse(uacRaw, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var uac);

        return new LdapUserEntry
        {
            DistinguishedName = entry.DistinguishedName,
            Username = GetAttr(entry, _config.UsernameAttribute) ?? string.Empty,
            DisplayName = GetAttr(entry, _config.DisplayNameAttribute),
            UserAccountControl = uac,
        };
    }

    private LdapConnection OpenConnection()
    {
        var identifier = new LdapDirectoryIdentifier(_config.LdapHost, _config.LdapPort);
        var conn = new LdapConnection(identifier)
        {
            AuthType = AuthType.Basic,
        };
        conn.SessionOptions.ProtocolVersion = 3;

        switch (_config.SecurityMode)
        {
            case LdapSecurityMode.Ldaps:
                conn.SessionOptions.SecureSocketLayer = true;
                if (_config.AllowInsecureTls)
                {
                    conn.SessionOptions.VerifyServerCertificate = (_, _) => true;
                }

                break;

            case LdapSecurityMode.StartTls:
                if (_config.AllowInsecureTls)
                {
                    conn.SessionOptions.VerifyServerCertificate = (_, _) => true;
                }

                conn.SessionOptions.StartTransportLayerSecurity(null);
                break;

            case LdapSecurityMode.None:
            default:
                break;
        }

        return conn;
    }

    private void BindServiceAccount(LdapConnection conn)
    {
        if (string.IsNullOrEmpty(_config.BindDn))
        {
            conn.AuthType = AuthType.Anonymous;
            conn.Bind();
            return;
        }

        conn.AuthType = AuthType.Basic;
        var password = ConfigEncryption.ResolveStored(_config.BindPassword);
        conn.Bind(new NetworkCredential(_config.BindDn, password));
    }

    private LdapUserEntry? FindUser(LdapConnection conn, string username)
    {
        var filter = _config.UserFilter.Replace("{username}", EscapeLdapFilter(username), StringComparison.Ordinal);
        var attrs = new[]
        {
            _config.UsernameAttribute,
            _config.DisplayNameAttribute,
            "distinguishedName",
            "memberOf",
        };

        var request = new SearchRequest(_config.SearchBase, filter, SearchScope.Subtree, attrs);
        var response = (SearchResponse)conn.SendRequest(request);

        if (response.Entries.Count == 0)
        {
            return null;
        }

        if (response.Entries.Count > 1)
        {
            _logger.LogWarning(
                "AD: filter '{Filter}' matched {Count} entries; using first.",
                filter,
                response.Entries.Count);
        }

        var entry = response.Entries[0];
        return new LdapUserEntry
        {
            DistinguishedName = entry.DistinguishedName,
            Username = GetAttr(entry, _config.UsernameAttribute) ?? username,
            DisplayName = GetAttr(entry, _config.DisplayNameAttribute),
            MemberOf = GetMultiAttr(entry, "memberOf"),
        };
    }

    private static string? GetAttr(SearchResultEntry entry, string name)
    {
        var attr = entry.Attributes[name];
        return attr is { Count: > 0 } ? attr[0] as string : null;
    }

    private static IReadOnlyList<string> GetMultiAttr(SearchResultEntry entry, string name)
    {
        var attr = entry.Attributes[name];
        if (attr is null || attr.Count == 0)
        {
            return Array.Empty<string>();
        }

        var values = new List<string>(attr.Count);
        for (var i = 0; i < attr.Count; i++)
        {
            if (attr[i] is string s)
            {
                values.Add(s);
            }
        }

        return values;
    }

    private static string EscapeLdapFilter(string input)
    {
        // RFC 4515 escaping for filter values.
        var sb = new System.Text.StringBuilder(input.Length);
        foreach (var c in input)
        {
            sb.Append(c switch
            {
                '\\' => "\\5c",
                '*' => "\\2a",
                '(' => "\\28",
                ')' => "\\29",
                '\0' => "\\00",
                _ => c.ToString(),
            });
        }

        return sb.ToString();
    }
}
