using TaskPilot.Domain.Identity.Users;

namespace TaskPilot.Domain.Identity.Auth;

public interface IAccessTokenIssuer
{
    AccessToken Issue(User user, DateTimeOffset now);
}
