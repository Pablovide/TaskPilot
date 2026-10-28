using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;

namespace TaskPilot.Domain.Identity.Teams;

// Identified by the member's UserId: a user is in a team at most once.
public sealed class TeamMember : Entity<UserId>
{
    private TeamMember()
    {
    }

    private TeamMember(UserId userId, DateTimeOffset joinedAt)
        : base(userId)
    {
        JoinedAt = joinedAt;
    }

    public DateTimeOffset JoinedAt { get; private set; }

    internal static TeamMember Join(UserId userId, DateTimeOffset joinedAt) => new(userId, joinedAt);
}
