using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using TaskPilot.Api.Auth;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Api.Contracts.Projects;

namespace TaskPilot.Api.Controllers.Projects;

public sealed class TeamsController : ApiControllerBase
{
    /// <summary>List teams.</summary>
    /// <remarks>moscow: must; command: query; authz: Authenticated</remarks>
    [HttpGet("teams", Name = "ListTeams")]
    [ProducesResponseType<TeamList>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<TeamList> ListTeams() =>
        NotImplementedYet();

    /// <summary>Create a team. Response header: Location.</summary>
    /// <remarks>moscow: must; command: Team.Create; authz: Administrator</remarks>
    [Authorize(Policy = AuthPolicies.AdminOnly)]
    [HttpPost("teams", Name = "CreateTeam")]
    [ProducesResponseType<TeamDto>(StatusCodes.Status201Created)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status403Forbidden)]
    [ProblemResponse(StatusCodes.Status409Conflict)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<TeamDto> CreateTeam([FromBody] CreateTeamRequest request) =>
        NotImplementedYet();

    /// <summary>Get a team with its members.</summary>
    /// <remarks>moscow: must; command: query; authz: Authenticated</remarks>
    [HttpGet("teams/{teamId:guid}", Name = "GetTeam")]
    [ProducesResponseType<TeamDto>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<TeamDto> GetTeam(Guid teamId) =>
        NotImplementedYet();
}
