namespace Jellyfin.Plugin.ActiveDirectory.Api;

/// <summary>Response for <c>POST ApplyPolicyToExistingUsers</c>.</summary>
/// <param name="Updated">Number of users whose policy was successfully updated.</param>
/// <param name="Total">Total plugin-owned users found.</param>
public sealed record ApplyPolicyResult(int Updated, int Total);
