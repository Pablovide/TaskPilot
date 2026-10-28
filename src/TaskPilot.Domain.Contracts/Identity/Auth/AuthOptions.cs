namespace TaskPilot.Domain.Identity.Auth;

public sealed class AuthOptions
{
    public static readonly TimeSpan DefaultRefreshTokenLifetime = TimeSpan.FromDays(7);

    public TimeSpan RefreshTokenLifetime { get; init; } = DefaultRefreshTokenLifetime;
}
