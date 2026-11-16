using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Identity.Teams;
using TaskPilot.Domain.Identity.Users;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Infrastructure.Identity;

// DECISION: lives in Infrastructure because it joins the Identity and Projects modules, which the Domain convention tests
// forbid inside the Domain; it only uses Domain ports.
// DECISION: an Admin reaches every existing project; a Member only the projects granted to one of their teams.
public sealed class ProjectAccessService(
    ICurrentUser currentUser,
    IProjectRepository projects,
    ITeamRepository teams,
    IUserRepository users) : IProjectAccessService
{
    public Task<bool> CanAccessAsync(ProjectId projectId, CancellationToken cancellationToken = default) =>
        CanAccessAsync(projectId, currentUser.UserId, currentUser.Role, cancellationToken);

    // DECISION: an unknown or inactive user has no access (indistinguishable from "no grant", A6).
    public async Task<bool> CanUserAccessAsync(ProjectId projectId, UserId userId, CancellationToken cancellationToken = default)
    {
        var user = await users.GetByIdAsync(userId, cancellationToken);
        return user is { IsActive: true } && await CanAccessAsync(projectId, user.Id, user.Role, cancellationToken);
    }

    private async Task<bool> CanAccessAsync(ProjectId projectId, UserId userId, Role role, CancellationToken cancellationToken)
    {
        var project = await projects.GetByIdAsync(projectId, cancellationToken);
        if (project is null)
        {
            return false;
        }

        if (role == Role.Admin)
        {
            return true;
        }

        var teamIds = await teams.GetTeamIdsForUserAsync(userId, cancellationToken);
        return project.HasAccess(teamIds);
    }
}
