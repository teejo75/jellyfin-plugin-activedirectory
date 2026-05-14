namespace Jellyfin.Plugin.ActiveDirectory.Api;

/// <summary>Response for <c>POST TestConnection</c>.</summary>
/// <param name="Success">Whether bind + search succeeded.</param>
/// <param name="Message">Status string or error description.</param>
public sealed record TestConnectionResult(bool Success, string Message);
