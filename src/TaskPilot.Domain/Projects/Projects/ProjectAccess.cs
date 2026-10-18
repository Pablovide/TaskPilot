using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;

namespace TaskPilot.Domain.Projects.Projects;

// The granted team is the identity of the grant: a team has at most one grant per project.
public sealed class ProjectAccess : Entity<TeamId>
{
    private ProjectAccess()
    {
    }

    private ProjectAccess(TeamId teamId, UserId grantedBy, DateTimeOffset grantedAt)
        : base(teamId)
    {
        GrantedBy = grantedBy;
        GrantedAt = grantedAt;
    }

    public UserId GrantedBy { get; private set; }

    public DateTimeOffset GrantedAt { get; private set; }

    internal static ProjectAccess Create(TeamId teamId, UserId grantedBy, DateTimeOffset grantedAt) =>
        new(teamId, grantedBy, grantedAt);
}
