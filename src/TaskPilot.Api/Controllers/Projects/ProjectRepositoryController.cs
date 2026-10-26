using Microsoft.AspNetCore.Mvc;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Api.Contracts.Projects;

namespace TaskPilot.Api.Controllers.Projects;

public sealed class ProjectRepositoryController : ApiControllerBase
{
    /// <summary>Get the repository link of a project.</summary>
    /// <remarks>moscow: must; command: query; authz: ProjectAccess</remarks>
    [HttpGet("projects/{projectId:guid}/repository", Name = "GetProjectRepository")]
    [ProducesResponseType<RepositoryLinkDto>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<RepositoryLinkDto> GetProjectRepository(Guid projectId) =>
        NotImplementedYet();

    /// <summary>Link a repository to a project. Response header: Location.</summary>
    /// <remarks>moscow: must; command: Project.LinkRepository; authz: ProjectAccess</remarks>
    [HttpPost("projects/{projectId:guid}/repository", Name = "LinkProjectRepository")]
    [ProducesResponseType<RepositoryLinkDto>(StatusCodes.Status201Created)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status409Conflict)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<RepositoryLinkDto> LinkProjectRepository(Guid projectId, [FromBody] RepositoryLinkRequest request) =>
        NotImplementedYet();

    /// <summary>Replace the repository link of a project.</summary>
    /// <remarks>moscow: should; command: Project.UpdateRepositoryLink; authz: ProjectAccess</remarks>
    [HttpPut("projects/{projectId:guid}/repository", Name = "UpdateProjectRepository")]
    [ProducesResponseType<RepositoryLinkDto>(StatusCodes.Status200OK)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<RepositoryLinkDto> UpdateProjectRepository(Guid projectId, [FromBody] RepositoryLinkRequest request) =>
        NotImplementedYet();

    /// <summary>Unlink the repository of a project.</summary>
    /// <remarks>moscow: should; command: Project.UnlinkRepository; authz: ProjectAccess</remarks>
    [HttpDelete("projects/{projectId:guid}/repository", Name = "UnlinkProjectRepository")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public IActionResult UnlinkProjectRepository(Guid projectId) =>
        NotImplementedYet();
}
