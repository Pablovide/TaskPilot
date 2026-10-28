using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Api.Contracts.Tasks;
using TaskPilot.Api.Http;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Tasks.Queries;

namespace TaskPilot.Api.Controllers.Tasks;

public sealed class ActivityController(TaskQueries queries, ICurrentUser currentUser) : ApiControllerBase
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
    public async Task<IActionResult> ListTaskActivity(
        [FromRoute] Guid taskId,
        [FromQuery, Range(1, 200)] int limit = 50,
        [FromQuery] string? cursor = null,
        CancellationToken cancellationToken = default)
    {
        var result = await queries.ListActivityAsync(taskId, currentUser.UserId.Value, currentUser.Role == Role.Admin, limit, cursor,
            cancellationToken);
        return result.ToActionResult(HttpContext, page =>
            Ok(new CursorPage<ActivityEntryDto>(page.Items.Select(entry => entry.ToActivityEntryDto()).ToList(), page.NextCursor)));
    }
}
