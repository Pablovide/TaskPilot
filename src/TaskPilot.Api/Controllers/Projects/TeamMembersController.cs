using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using TaskPilot.Api.Auth;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Api.Contracts.Projects;
using TaskPilot.Api.Http;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Identity.Teams;

namespace TaskPilot.Api.Controllers.Projects;

public sealed class TeamMembersController(TeamCommands commands, TimeProvider clock) : ApiControllerBase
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
    public async Task<IActionResult> AddTeamMember(
        Guid teamId, [FromBody] AddTeamMemberRequest request, CancellationToken cancellationToken = default)
    {
        var result = await commands.AddMemberAsync(new TeamId(teamId), new UserId(request.UserId), clock.GetUtcNow(), cancellationToken);
        return result.ToActionResult(HttpContext, team =>
        {
            var member = team.Members.First(m => m.UserId == request.UserId);
            return Created($"/{ApiRoutes.Prefix}/teams/{teamId}/members/{member.UserId}", member.ToTeamMemberDto());
        });
    }

    /// <summary>Remove a user from a team.</summary>
    /// <remarks>moscow: must; command: Team.RemoveMember; authz: Administrator</remarks>
    [Authorize(Policy = AuthPolicies.AdminOnly)]
    [HttpDelete("teams/{teamId:guid}/members/{userId:guid}", Name = "RemoveTeamMember")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status403Forbidden)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> RemoveTeamMember(Guid teamId, Guid userId, CancellationToken cancellationToken = default)
    {
        var result = await commands.RemoveMemberAsync(new TeamId(teamId), new UserId(userId), cancellationToken);
        return result.ToActionResult(HttpContext, NoContent);
    }
}
