using System.Collections.Generic;

namespace Jellyfin.Plugin.ActiveDirectory.Api;

/// <summary>Response for <c>POST TestUserSearch</c>.</summary>
/// <param name="Success">Whether the search ran successfully.</param>
/// <param name="Message">A human-readable status or error message.</param>
/// <param name="Count">The number of users returned (capped).</param>
/// <param name="Users">The sampled users.</param>
public sealed record TestUserSearchResult(bool Success, string Message, int Count, IReadOnlyList<AdUserDto> Users);
