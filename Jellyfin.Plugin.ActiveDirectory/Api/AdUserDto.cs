namespace Jellyfin.Plugin.ActiveDirectory.Api;

/// <summary>A single AD user row returned by the test-user-search endpoint.</summary>
/// <param name="Username">The canonical username.</param>
/// <param name="DisplayName">The display name, if any.</param>
/// <param name="DistinguishedName">The full DN.</param>
/// <param name="Disabled">Whether the account is disabled in AD.</param>
public sealed record AdUserDto(string Username, string? DisplayName, string DistinguishedName, bool Disabled);
