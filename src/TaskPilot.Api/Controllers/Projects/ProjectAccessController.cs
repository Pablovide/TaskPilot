using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using TaskPilot.Api.Auth;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Api.Contracts.Projects;

namespace TaskPilot.Api.Controllers.Projects;

public sealed class ProjectAccessController : ApiControllerBase
{
    /// <summary>List the teams with access to a project.</summary>
    /// <remarks>moscow: must; command: query; authz: ProjectAccess</remarks>
    [HttpGet("projects/{projectId:guid}/access", Name = "ListProjectAccess")]
    [ProducesResponseType<ProjectAccessList>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<ProjectAccessList> ListProjectAccess(Guid projectId) =>
        NotImplementedYet();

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
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<ProjectAccessDto> GrantProjectAccess(Guid projectId, [FromBody] GrantProjectAccessRequest request) =>
        NotImplementedYet();

    /// <summary>Revoke a team's access to a project.</summary>
    /// <remarks>moscow: must; command: Project.RevokeAccess; authz: Administrator</remarks>
    [Authorize(Policy = AuthPolicies.AdminOnly)]
    [HttpDelete("projects/{projectId:guid}/access/{teamId:guid}", Name = "RevokeProjectAccess")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status403Forbidden)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public IActionResult RevokeProjectAccess(Guid projectId, Guid teamId) =>
        NotImplementedYet();
}
