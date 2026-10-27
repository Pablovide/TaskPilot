using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Teams;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Domain.Identity.Auth;

public sealed class ProjectAccessService(
    ICurrentUser currentUser,
    IProjectRepository projects,
    ITeamRepository teams) : IProjectAccessService
{
    public async Task<bool> CanAccessAsync(ProjectId projectId, CancellationToken cancellationToken = default) =>
        (await GetAccessibleAsync(projectId, cancellationToken)).IsSuccess;

    // DECISION: an Admin reaches every existing project; a Member only the projects granted to one of their teams.
    public async Task<Result<Project>> GetAccessibleAsync(ProjectId projectId, CancellationToken cancellationToken = default)
    {
        var project = await projects.GetByIdAsync(projectId, cancellationToken);
        if (project is null)
        {
            return Result.Failure<Project>(AuthErrors.ProjectNotFound);
        }

        if (currentUser.Role == Role.Admin)
        {
            return Result.Success(project);
        }

        var teamIds = await teams.GetTeamIdsForUserAsync(currentUser.UserId, cancellationToken);
        return project.HasAccess(teamIds)
            ? Result.Success(project)
            : Result.Failure<Project>(AuthErrors.ProjectNotFound);
    }
}
