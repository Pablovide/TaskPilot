using TaskPilot.Domain.Identity.Users;

namespace TaskPilot.Domain.Identity.Auth;

/// <summary>Outcome of a login or refresh. <see cref="RefreshToken"/> is the plain value for the cookie, never stored.</summary>
public sealed record AuthSessionResult(
    User User,
    AccessToken AccessToken,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt);
