using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Auth;

namespace TaskPilot.Api.Auth;

/// <summary><see cref="ICurrentUser"/> over the claims of the validated access token.</summary>
public sealed class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public UserId UserId =>
        Guid.TryParse(accessor.HttpContext?.User.FindFirst(AuthClaims.Subject)?.Value, out var id)
            ? UserId.From(id)
            : throw new InvalidOperationException("There is no authenticated user on this request.");

    public Role Role =>
        Enum.TryParse<Role>(accessor.HttpContext?.User.FindFirst(AuthClaims.Role)?.Value, out var role) && Enum.IsDefined(role)
            ? role
            : throw new InvalidOperationException("There is no authenticated user on this request.");
}
