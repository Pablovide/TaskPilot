using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Api.Contracts.Tasks;

namespace TaskPilot.Api.Controllers.Tasks;

public sealed class ActivityController : ApiControllerBase
{
    /// <summary>List the activity history of a task</summary>
    /// <remarks>moscow: should; command: query; authz: ProjectAccess</remarks>
    [HttpGet("tasks/{taskId:guid}/activity", Name = "ListTaskActivity")]
    [Produces("application/json")]
    [ProducesResponseType<CursorPage<ActivityEntryDto>>(StatusCodes.Status200OK)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<CursorPage<ActivityEntryDto>> ListTaskActivity(
        [FromRoute] Guid taskId,
        [FromQuery, Range(1, 200)] int limit = 50,
        [FromQuery] string? cursor = null)
    {
        return NotImplementedYet();
    }
}
