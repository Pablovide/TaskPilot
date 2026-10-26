using Microsoft.AspNetCore.Mvc;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Api.Contracts.Tasks;

namespace TaskPilot.Api.Controllers.Tasks;

public sealed class BoardController : ApiControllerBase
{
    /// <summary>Get the board of a project</summary>
    /// <remarks>moscow: must; command: query; authz: ProjectAccess</remarks>
    [HttpGet("projects/{projectId:guid}/board", Name = "GetBoard")]
    [Produces("application/json")]
    [ProducesResponseType<Board>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<Board> GetBoard([FromRoute] Guid projectId)
    {
        return NotImplementedYet();
    }
}
