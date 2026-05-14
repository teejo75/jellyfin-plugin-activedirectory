using System;
using System.Collections.Generic;
using System.DirectoryServices.Protocols;
using System.Net;
using Jellyfin.Plugin.ActiveDirectory.Configuration;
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
    /// Returns the set of <c>sAMAccountName</c> values currently present under the search base.
    /// Used by the stale-user prune task.
    /// </summary>
    /// <returns>A set of usernames (case-insensitive).</returns>
    public HashSet<string> ListAllUsernames()
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var conn = OpenConnection();
            BindServiceAccount(conn);

            var filter = "(objectClass=user)";
            var request = new SearchRequest(
                _config.SearchBase,
                filter,
                SearchScope.Subtree,
                _config.UsernameAttribute);

            var response = (SearchResponse)conn.SendRequest(request);
            foreach (SearchResultEntry entry in response.Entries)
            {
                var attr = entry.Attributes[_config.UsernameAttribute];
                if (attr is null || attr.Count == 0)
                {
                    continue;
                }

                var value = attr[0] as string;
                if (!string.IsNullOrEmpty(value))
                {
                    result.Add(value);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "AD: failed to enumerate users for prune");
            throw;
        }

        return result;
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
        conn.Bind(new NetworkCredential(_config.BindDn, _config.BindPassword));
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
