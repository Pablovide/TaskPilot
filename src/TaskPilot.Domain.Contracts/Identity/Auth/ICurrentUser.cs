using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Identity.Auth;

/// <summary>The authenticated caller of the current request. Only resolved on requests that passed authentication.</summary>
public interface ICurrentUser
{
    UserId UserId { get; }

    Role Role { get; }
}
