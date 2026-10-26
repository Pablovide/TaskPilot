using Microsoft.AspNetCore.Mvc;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Api.Contracts.Tasks;

namespace TaskPilot.Api.Controllers.Tasks;

public sealed class LinksController : ApiControllerBase
{
    /// <summary>Link a task to another task</summary>
    /// <remarks>
    /// moscow: could; command: TaskItem.AddLink; authz: ProjectAccess.
    /// Response headers: Location.
    /// </remarks>
    [HttpPost("tasks/{taskId:guid}/links", Name = "AddLink")]
    [Produces("application/json")]
    [ProducesResponseType<TaskLinkDto>(StatusCodes.Status201Created)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status409Conflict)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<TaskLinkDto> AddLink([FromRoute] Guid taskId, [FromBody] AddLinkRequest request)
    {
        return NotImplementedYet();
    }

    /// <summary>Remove a link</summary>
    /// <remarks>moscow: could; command: TaskItem.RemoveLink; authz: ProjectAccess</remarks>
    [HttpDelete("tasks/{taskId:guid}/links/{linkId:guid}", Name = "RemoveLink")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status412PreconditionFailed)]
    [ProblemResponse(StatusCodes.Status428PreconditionRequired)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public IActionResult RemoveLink(
        [FromRoute] Guid taskId,
        [FromRoute] Guid linkId,
        [FromHeader(Name = "If-Match")] string ifMatch)
    {
        return NotImplementedYet();
    }
}
