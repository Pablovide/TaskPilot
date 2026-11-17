using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using TaskPilot.Api.Auth;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Api.Contracts.Projects;
using TaskPilot.Api.Http;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Projects.Commands;
using TaskPilot.Domain.Projects.Queries;

namespace TaskPilot.Api.Controllers.Projects;

public sealed class ProjectAccessController(
    ProjectDetailQueries queries,
    ProjectCommands commands,
    ICurrentUser currentUser,
    TimeProvider clock) : ApiControllerBase
{
    /// <summary>List the teams with access to a project.</summary>
    /// <remarks>moscow: must; command: query; authz: ProjectAccess</remarks>
    [HttpGet("projects/{projectId:guid}/access", Name = "ListProjectAccess")]
    [ProducesResponseType<ProjectAccessList>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> ListProjectAccess(Guid projectId, CancellationToken cancellationToken = default)
    {
        var result = await queries.ListAccessAsync(new ProjectId(projectId), cancellationToken);
        return result.ToActionResult(
            HttpContext, items => Ok(new ProjectAccessList { Items = items.Select(a => a.ToProjectAccessDto()).ToList() }));
    }

    /// <summary>Grant a team access to a project. Response header: Location.</summary>
    /// <remarks>moscow: must; command: Project.GrantAccess; authz: Administrator</remarks>
    [Authorize(Policy = AuthPolicies.AdminOnly)]
    [HttpPost("projects/{projectId:guid}/access", Name = "GrantProjectAccess")]
    [ProducesResponseType<ProjectAccessDto>(StatusCodes.Status201Created)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status403Forbidden)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status409Conflict)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> GrantProjectAccess(
        Guid projectId, [FromBody] GrantProjectAccessRequest request, CancellationToken cancellationToken = default)
    {
        var result = await commands.GrantAccessAsync(
            new ProjectId(projectId), new TeamId(request.TeamId), currentUser.UserId, currentUser.Role, clock.GetUtcNow(), cancellationToken);
        return result.ToActionResult(
            HttpContext, access => Created($"/{ApiRoutes.Prefix}/projects/{projectId}/access/{access.TeamId}", access.ToProjectAccessDto()));
    }

    /// <summary>Revoke a team's access to a project.</summary>
    /// <remarks>moscow: must; command: Project.RevokeAccess; authz: Administrator</remarks>
    [Authorize(Policy = AuthPolicies.AdminOnly)]
    [HttpDelete("projects/{projectId:guid}/access/{teamId:guid}", Name = "RevokeProjectAccess")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status403Forbidden)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> RevokeProjectAccess(Guid projectId, Guid teamId, CancellationToken cancellationToken = default)
    {
        var result = await commands.RevokeAccessAsync(new ProjectId(projectId), new TeamId(teamId), currentUser.Role, clock.GetUtcNow(), cancellationToken);
        return result.ToActionResult(HttpContext, NoContent);
    }
}
