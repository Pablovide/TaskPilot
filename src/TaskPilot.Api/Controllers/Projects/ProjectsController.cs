using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using TaskPilot.Api.Auth;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Api.Contracts.Projects;
using TaskPilot.Api.Http;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Projects.Commands;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Projects.Queries;

namespace TaskPilot.Api.Controllers.Projects;

public sealed class ProjectsController(
    ProjectQueries queries,
    ProjectDetailQueries detailQueries,
    ProjectCommands commands,
    ICurrentUser currentUser,
    TimeProvider clock) : ApiControllerBase
{
    /// <summary>List the projects visible to the caller.</summary>
    /// <remarks>moscow: must; command: query; authz: Authenticated</remarks>
    [HttpGet("projects", Name = "ListProjects")]
    [ProducesResponseType<ProjectList>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<ProjectList>> ListProjects([FromQuery] bool includeArchived = false,
        CancellationToken cancellationToken = default)
    {
        var projects = await queries.ListAsync(currentUser.UserId.Value, currentUser.Role, includeArchived, cancellationToken);
        return Ok(new ProjectList { Items = projects.Select(p => p.ToProjectDto()).ToList() });
    }

    /// <summary>Create a project. Response header: Location.</summary>
    /// <remarks>moscow: must; command: Project.Create; authz: Administrator</remarks>
    [Authorize(Policy = AuthPolicies.AdminOnly)]
    [HttpPost("projects", Name = "CreateProject")]
    [ProducesResponseType<ProjectDto>(StatusCodes.Status201Created)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status403Forbidden)]
    [ProblemResponse(StatusCodes.Status409Conflict)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> CreateProject([FromBody] CreateProjectRequest request, CancellationToken cancellationToken = default)
    {
        var result = await commands.CreateAsync(request.Name, request.Key, request.Description, currentUser.UserId, currentUser.Role,
            clock.GetUtcNow(), cancellationToken);
        return result.ToFieldResult(
            HttpContext, project => Created($"/{ApiRoutes.Prefix}/projects/{project.Id}", project.ToProjectDto()));
    }

    /// <summary>Get a project.</summary>
    /// <remarks>moscow: must; command: query; authz: ProjectAccess</remarks>
    [HttpGet("projects/{projectId:guid}", Name = "GetProject")]
    [ProducesResponseType<ProjectDto>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> GetProject(Guid projectId, CancellationToken cancellationToken = default)
    {
        var result = await detailQueries.GetAsync(new ProjectId(projectId), currentUser.UserId, currentUser.Role, cancellationToken);
        return result.ToActionResult(HttpContext, project => Ok(project.ToProjectDto()));
    }

    /// <summary>Archive a project.</summary>
    /// <remarks>moscow: should; command: Project.Archive; authz: Administrator</remarks>
    [Authorize(Policy = AuthPolicies.AdminOnly)]
    [HttpPost("projects/{projectId:guid}/archival", Name = "ArchiveProject")]
    [ProducesResponseType<ProjectDto>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status403Forbidden)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status409Conflict)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> ArchiveProject(Guid projectId, CancellationToken cancellationToken = default)
    {
        var result = await commands.ArchiveAsync(new ProjectId(projectId), currentUser.UserId, currentUser.Role, cancellationToken);
        return result.ToActionResult(HttpContext, project => Ok(project.ToProjectDto()));
    }

    /// <summary>Unarchive a project.</summary>
    /// <remarks>moscow: should; command: Project.Unarchive; authz: Administrator</remarks>
    [Authorize(Policy = AuthPolicies.AdminOnly)]
    [HttpDelete("projects/{projectId:guid}/archival", Name = "UnarchiveProject")]
    [ProducesResponseType<ProjectDto>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status403Forbidden)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status409Conflict)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> UnarchiveProject(Guid projectId, CancellationToken cancellationToken = default)
    {
        var result = await commands.UnarchiveAsync(new ProjectId(projectId), currentUser.UserId, currentUser.Role, cancellationToken);
        return result.ToActionResult(HttpContext, project => Ok(project.ToProjectDto()));
    }
}
