using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Api.Contracts.Projects;

namespace TaskPilot.Api.Controllers.Projects;

public sealed class ProjectMembersController : ApiControllerBase
{
    /// <summary>List the users who can work on a project.</summary>
    /// <remarks>moscow: must; command: query; authz: ProjectAccess</remarks>
    [HttpGet("projects/{projectId:guid}/members", Name = "ListProjectMembers")]
    [ProducesResponseType<CursorPage<ProjectMember>>(StatusCodes.Status200OK)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<CursorPage<ProjectMember>> ListProjectMembers(Guid projectId, [FromQuery, Range(1, 200)] int limit = 50, [FromQuery] string? cursor = null) =>
        NotImplementedYet();
}
