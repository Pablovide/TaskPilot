using Microsoft.AspNetCore.Mvc;
using TaskPilot.Api.Contracts.Agents;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Api.Contracts.Tasks;
using TaskPilot.Api.Http;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Tasks.Queries;

namespace TaskPilot.Api.Controllers.Tasks;

public sealed class TasksController(TaskQueries queries, ICurrentUser currentUser) : ApiControllerBase
{
    /// <summary>Create a task</summary>
    /// <remarks>
    /// moscow: must; command: TaskItem.Create; authz: ProjectAccess.
    /// Response headers: ETag, Location.
    /// </remarks>
    [HttpPost("projects/{projectId:guid}/tasks", Name = "CreateTask")]
    [Produces("application/json")]
    [ProducesResponseType<TaskDto>(StatusCodes.Status201Created)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status409Conflict)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<TaskDto> CreateTask([FromRoute] Guid projectId, [FromBody] CreateTaskRequest request)
    {
        return NotImplementedYet();
    }

    /// <summary>Get a task</summary>
    /// <remarks>
    /// moscow: must; command: query; authz: ProjectAccess.
    /// Response headers: ETag.
    /// </remarks>
    [HttpGet("tasks/{taskId:guid}", Name = "GetTask")]
    [Produces("application/json")]
    [ProducesResponseType<TaskDto>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> GetTask([FromRoute] Guid taskId, CancellationToken cancellationToken = default)
    {
        var result = await queries.GetAsync(taskId, currentUser.UserId.Value, currentUser.Role == Role.Admin, cancellationToken);
        return result.ToActionResult(HttpContext, task =>
        {
            Response.Headers.ETag = $"\"{task.Version}\"";
            return Ok(task.ToTaskDto());
        });
    }

    /// <summary>Edit the editable fields of a task (merge patch)</summary>
    /// <remarks>
    /// moscow: should; command: TaskItem.Move; authz: ProjectAccess.
    /// Response headers: ETag.
    /// </remarks>
    [HttpPatch("tasks/{taskId:guid}", Name = "UpdateTask")]
    [Consumes("application/merge-patch+json")]
    [Produces("application/json")]
    [ProducesResponseType<TaskDto>(StatusCodes.Status200OK)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status409Conflict)]
    [ProblemResponse(StatusCodes.Status412PreconditionFailed)]
    [ProblemResponse(StatusCodes.Status415UnsupportedMediaType)]
    [ProblemResponse(StatusCodes.Status428PreconditionRequired)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<TaskDto> UpdateTask(
        [FromRoute] Guid taskId,
        [FromHeader(Name = "If-Match")] string ifMatch,
        [FromBody] UpdateTaskRequest request)
    {
        return NotImplementedYet();
    }

    /// <summary>Move a task to another column</summary>
    /// <remarks>
    /// moscow: must; command: TaskTransitions.ForDrag; authz: ProjectAccess.
    /// Response headers: ETag.
    /// </remarks>
    [HttpPost("tasks/{taskId:guid}/moves", Name = "MoveTask")]
    [Produces("application/json")]
    [ProducesResponseType<TaskDto>(StatusCodes.Status200OK)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status409Conflict)]
    [ProblemResponse(StatusCodes.Status412PreconditionFailed)]
    [ProblemResponse(StatusCodes.Status428PreconditionRequired)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<TaskDto> MoveTask(
        [FromRoute] Guid taskId,
        [FromHeader(Name = "If-Match")] string ifMatch,
        [FromBody] MoveTaskRequest request)
    {
        return NotImplementedYet();
    }

    /// <summary>Promote a task from Backlog to ToDo</summary>
    /// <remarks>
    /// moscow: must; command: TaskItem.PromoteToToDo; authz: ProjectAccess.
    /// Response headers: ETag.
    /// </remarks>
    [HttpPost("tasks/{taskId:guid}/promotion", Name = "PromoteTask")]
    [Produces("application/json")]
    [ProducesResponseType<TaskDto>(StatusCodes.Status200OK)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status409Conflict)]
    [ProblemResponse(StatusCodes.Status412PreconditionFailed)]
    [ProblemResponse(StatusCodes.Status428PreconditionRequired)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<TaskDto> PromoteTask(
        [FromRoute] Guid taskId,
        [FromHeader(Name = "If-Match")] string ifMatch,
        [FromBody] PromoteTaskRequest request)
    {
        return NotImplementedYet();
    }

    /// <summary>Flag a task as blocked</summary>
    /// <remarks>
    /// moscow: should; command: TaskItem.FlagBlocked; authz: ProjectAccess.
    /// Response headers: ETag.
    /// </remarks>
    [HttpPost("tasks/{taskId:guid}/block", Name = "BlockTask")]
    [Produces("application/json")]
    [ProducesResponseType<TaskDto>(StatusCodes.Status200OK)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status409Conflict)]
    [ProblemResponse(StatusCodes.Status412PreconditionFailed)]
    [ProblemResponse(StatusCodes.Status428PreconditionRequired)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<TaskDto> BlockTask(
        [FromRoute] Guid taskId,
        [FromHeader(Name = "If-Match")] string ifMatch,
        [FromBody] BlockTaskRequest request)
    {
        return NotImplementedYet();
    }

    /// <summary>Clear the blocked flag of a task</summary>
    /// <remarks>
    /// moscow: should; command: TaskItem.ClearBlock; authz: ProjectAccess.
    /// Response headers: ETag.
    /// </remarks>
    [HttpPost("tasks/{taskId:guid}/unblock", Name = "UnblockTask")]
    [Produces("application/json")]
    [ProducesResponseType<TaskDto>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status409Conflict)]
    [ProblemResponse(StatusCodes.Status412PreconditionFailed)]
    [ProblemResponse(StatusCodes.Status428PreconditionRequired)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<TaskDto> UnblockTask(
        [FromRoute] Guid taskId,
        [FromHeader(Name = "If-Match")] string ifMatch)
    {
        return NotImplementedYet();
    }

    /// <summary>Assign or reassign a task</summary>
    /// <remarks>
    /// moscow: must; command: TaskItem.Assign | TaskItem.Reassign; authz: ProjectAccess.
    /// Response headers: ETag (200), Location (202).
    /// </remarks>
    [HttpPut("tasks/{taskId:guid}/assignee", Name = "AssignTask")]
    [Produces("application/json")]
    [ProducesResponseType<TaskDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<AgentRunResponse>(StatusCodes.Status202Accepted)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status409Conflict)]
    [ProblemResponse(StatusCodes.Status412PreconditionFailed)]
    [ProblemResponse(StatusCodes.Status428PreconditionRequired)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public IActionResult AssignTask(
        [FromRoute] Guid taskId,
        [FromHeader(Name = "If-Match")] string ifMatch,
        [FromBody] AssignTaskRequest request)
    {
        return NotImplementedYet();
    }
}
