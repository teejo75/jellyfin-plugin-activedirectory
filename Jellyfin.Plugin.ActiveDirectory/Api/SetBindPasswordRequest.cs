namespace Jellyfin.Plugin.ActiveDirectory.Api;

/// <summary>Body for <c>POST BindPassword</c>.</summary>
/// <param name="Password">The plaintext password to store encrypted.</param>
public sealed record SetBindPasswordRequest(string? Password);
