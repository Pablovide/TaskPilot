using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using TaskPilot.Api.Auth;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Api.Contracts.Projects;

namespace TaskPilot.Api.Controllers.Projects;

public sealed class TeamMembersController : ApiControllerBase
{
    /// <summary>Add a user to a team. Response header: Location.</summary>
    /// <remarks>moscow: must; command: Team.AddMember; authz: Administrator</remarks>
    [Authorize(Policy = AuthPolicies.AdminOnly)]
    [HttpPost("teams/{teamId:guid}/members", Name = "AddTeamMember")]
    [ProducesResponseType<TeamMemberDto>(StatusCodes.Status201Created)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status403Forbidden)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status409Conflict)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<TeamMemberDto> AddTeamMember(Guid teamId, [FromBody] AddTeamMemberRequest request) =>
        NotImplementedYet();

    /// <summary>Remove a user from a team.</summary>
    /// <remarks>moscow: must; command: Team.RemoveMember; authz: Administrator</remarks>
    [Authorize(Policy = AuthPolicies.AdminOnly)]
    [HttpDelete("teams/{teamId:guid}/members/{userId:guid}", Name = "RemoveTeamMember")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status403Forbidden)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public IActionResult RemoveTeamMember(Guid teamId, Guid userId) =>
        NotImplementedYet();
}
