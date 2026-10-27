using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Identity.Teams;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Infrastructure.Identity;

// DECISION: lives in Infrastructure because it joins the Identity and Projects modules, which the Domain convention tests
// forbid inside the Domain; it only uses Domain ports.
// DECISION: an Admin reaches every existing project; a Member only the projects granted to one of their teams.
public sealed class ProjectAccessService(
    ICurrentUser currentUser,
    IProjectRepository projects,
    ITeamRepository teams) : IProjectAccessService
{
    public async Task<bool> CanAccessAsync(ProjectId projectId, CancellationToken cancellationToken = default)
    {
        var project = await projects.GetByIdAsync(projectId, cancellationToken);
        if (project is null)
        {
            return false;
        }

        if (currentUser.Role == Role.Admin)
        {
            return true;
        }

        var teamIds = await teams.GetTeamIdsForUserAsync(currentUser.UserId, cancellationToken);
        return project.HasAccess(teamIds);
    }
}
