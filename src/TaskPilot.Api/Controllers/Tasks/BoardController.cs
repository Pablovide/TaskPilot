using Microsoft.AspNetCore.Mvc;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Api.Contracts.Tasks;
using TaskPilot.Api.Http;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Tasks.Queries;

namespace TaskPilot.Api.Controllers.Tasks;

public sealed class BoardController(BoardQueries queries, ICurrentUser currentUser) : ApiControllerBase
{
    /// <summary>Get the board of a project</summary>
    /// <remarks>moscow: must; command: query; authz: ProjectAccess</remarks>
    [HttpGet("projects/{projectId:guid}/board", Name = "GetBoard")]
    [Produces("application/json")]
    [ProducesResponseType<Board>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> GetBoard([FromRoute] Guid projectId, CancellationToken cancellationToken = default)
    {
        var result = await queries.GetAsync(projectId, currentUser.UserId.Value, currentUser.Role == Role.Admin, cancellationToken);
        return result.ToActionResult(HttpContext, board => Ok(board.ToBoard()));
    }
}
