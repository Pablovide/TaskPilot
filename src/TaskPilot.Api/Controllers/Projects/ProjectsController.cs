using Microsoft.AspNetCore.Mvc;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Api.Contracts.Projects;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Projects.Queries;

namespace TaskPilot.Api.Controllers.Projects;

public sealed class ProjectsController : ApiControllerBase
{
    private readonly ProjectQueries _queries;
    private readonly ICurrentUser _currentUser;

    public ProjectsController(ProjectQueries queries, ICurrentUser currentUser)
    {
        _queries = queries;
        _currentUser = currentUser;
    }
    /// <summary>List the projects visible to the caller.</summary>
    /// <remarks>moscow: must; command: query; authz: Authenticated</remarks>
    [HttpGet("projects", Name = "ListProjects")]
    [ProducesResponseType<ProjectList>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<ProjectList>> ListProjects([FromQuery] bool includeArchived = false,
        CancellationToken cancellationToken = default)
    {
        var projects = await _queries.ListAsync(_currentUser.UserId.Value, _currentUser.Role, includeArchived, cancellationToken);
        return Ok(new ProjectList
        {
            Items = projects.Select(p => new ProjectDto
            {
                Id = p.Id,
                Name = p.Name,
                Key = p.Key,
                Description = p.Description,
                CreatedAt = p.CreatedAt,
                Archived = p.Archived,
                HasRepository = p.HasRepository,
                Role = p.Role,
                MemberCount = p.MemberCount,
                OpenTaskCount = p.OpenTaskCount,
                TotalTaskCount = p.TotalTaskCount,
                LastActivityAt = p.LastActivityAt,
            }).ToList()
        });
    }

    /// <summary>Create a project. Response header: Location.</summary>
    /// <remarks>moscow: must; command: Project.Create; authz: Administrator</remarks>
    [HttpPost("projects", Name = "CreateProject")]
    [ProducesResponseType<ProjectDto>(StatusCodes.Status201Created)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status403Forbidden)]
    [ProblemResponse(StatusCodes.Status409Conflict)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<ProjectDto> CreateProject([FromBody] CreateProjectRequest request) =>
        NotImplementedYet();

    /// <summary>Get a project.</summary>
    /// <remarks>moscow: must; command: query; authz: ProjectAccess</remarks>
    [HttpGet("projects/{projectId:guid}", Name = "GetProject")]
    [ProducesResponseType<ProjectDto>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<ProjectDto> GetProject(Guid projectId) =>
        NotImplementedYet();

    /// <summary>Archive a project.</summary>
    /// <remarks>moscow: should; command: Project.Archive; authz: Administrator</remarks>
    [HttpPost("projects/{projectId:guid}/archival", Name = "ArchiveProject")]
    [ProducesResponseType<ProjectDto>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status403Forbidden)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status409Conflict)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<ProjectDto> ArchiveProject(Guid projectId) =>
        NotImplementedYet();

    /// <summary>Unarchive a project.</summary>
    /// <remarks>moscow: should; command: Project.Unarchive; authz: Administrator</remarks>
    [HttpDelete("projects/{projectId:guid}/archival", Name = "UnarchiveProject")]
    [ProducesResponseType<ProjectDto>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status403Forbidden)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status409Conflict)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<ProjectDto> UnarchiveProject(Guid projectId) =>
        NotImplementedYet();
}
