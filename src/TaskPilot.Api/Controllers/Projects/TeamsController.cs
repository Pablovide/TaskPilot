using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using TaskPilot.Api.Auth;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Api.Contracts.Projects;
using TaskPilot.Api.Http;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Identity.Teams;

namespace TaskPilot.Api.Controllers.Projects;

public sealed class TeamsController(
    TeamQueries queries,
    TeamCommands commands,
    ICurrentUser currentUser,
    TimeProvider clock) : ApiControllerBase
{
    /// <summary>List teams.</summary>
    /// <remarks>moscow: must; command: query; authz: Authenticated</remarks>
    [HttpGet("teams", Name = "ListTeams")]
    [ProducesResponseType<TeamList>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> ListTeams(CancellationToken cancellationToken = default)
    {
        var teams = await queries.ListAsync(currentUser.UserId.Value, currentUser.Role == Role.Admin, cancellationToken);
        return Ok(new TeamList { Items = teams.Select(t => t.ToTeamDto()).ToList() });
    }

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
    public async Task<IActionResult> CreateTeam([FromBody] CreateTeamRequest request, CancellationToken cancellationToken = default)
    {
        var result = await commands.CreateAsync(request.Name, clock.GetUtcNow(), cancellationToken);
        return result.ToFieldResult(HttpContext, team => Created($"/{ApiRoutes.Prefix}/teams/{team.Id}", team.ToTeamDto()));
    }

    /// <summary>Get a team with its members.</summary>
    /// <remarks>moscow: must; command: query; authz: Authenticated</remarks>
    [HttpGet("teams/{teamId:guid}", Name = "GetTeam")]
    [ProducesResponseType<TeamDto>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> GetTeam(Guid teamId, CancellationToken cancellationToken = default)
    {
        var result = await queries.GetAsync(teamId, currentUser.UserId.Value, currentUser.Role == Role.Admin, cancellationToken);
        return result.ToActionResult(HttpContext, team => Ok(team.ToTeamDto()));
    }
}
