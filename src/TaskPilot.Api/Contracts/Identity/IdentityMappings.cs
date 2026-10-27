using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Identity.Users;

namespace TaskPilot.Api.Contracts.Identity;

public static class IdentityMappings
{
    public static MeDto ToMeDto(this User user) => new()
    {
        Id = user.Id.Value,
        Email = user.Email.Value,
        DisplayName = user.DisplayName.Value,
        Role = user.Role,
        IsActive = user.IsActive,
        CreatedAt = user.CreatedAt.ToUniversalTime(),
    };

    public static AuthSession ToAuthSession(this AuthSessionResult session) => new()
    {
        AccessToken = session.AccessToken.Value,
        TokenType = "Bearer",
        ExpiresIn = session.AccessToken.ExpiresInSeconds,
        User = session.User.ToMeDto(),
    };
}
