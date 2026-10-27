using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Identity;

public interface ICurrentUser
{
    Guid UserId { get; }

    Role Role { get; }
}
