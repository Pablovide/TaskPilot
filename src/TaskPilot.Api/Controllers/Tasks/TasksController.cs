using Microsoft.AspNetCore.Mvc;
using TaskPilot.Api.Contracts.Agents;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Api.Contracts.Tasks;
using TaskPilot.Api.Http;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.Commands;
using TaskPilot.Domain.Tasks.Queries;

namespace TaskPilot.Api.Controllers.Tasks;

public sealed class TasksController(TaskQueries queries, TaskCommands commands, ICurrentUser currentUser, TimeProvider clock) : ApiControllerBase
{
    private CommandUser Me => new(currentUser.UserId, currentUser.Role == Role.Admin);

    private IActionResult Respond(Result<TaskDetailReadModel> result, Func<TaskDetailReadModel, IActionResult>? onSuccess = null)
    {
        if (result.IsSuccess)
        {
            Response.Headers.ETag = IfMatchHeader.Format(result.Value.Version);
            return onSuccess?.Invoke(result.Value) ?? Ok(result.Value.ToTaskDto());
        }

        return result.Error.ToProblem(HttpContext, TaskErrorFields.For(result.Error));
    }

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
    public async Task<IActionResult> CreateTask(
        [FromRoute] Guid projectId, [FromBody] CreateTaskRequest request, CancellationToken cancellationToken = default)
    {
        var result = await commands.CreateAsync(new ProjectId(projectId), request.Title, request.Description, Me, clock.GetUtcNow(), cancellationToken);
        return Respond(result, task => Created($"/{ApiRoutes.Prefix}/tasks/{task.Id}", task.ToTaskDto()));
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
            Response.Headers.ETag = IfMatchHeader.Format(task.Version);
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
    public async Task<IActionResult> UpdateTask(
        [FromRoute] Guid taskId,
        [FromHeader(Name = IfMatchHeader.Name)] string? ifMatch,
        [FromBody] UpdateTaskRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!IfMatchHeader.TryParse(ifMatch, HttpContext, out var expectedVersion, out var problem))
        {
            return problem;
        }

        // DECISION (review 1 #3): the empty patch and `title: null` are decided by the service after the guard (A3 order);
        // only the malformed position (a binding concern, like a malformed If-Match) is rejected here.
        var position = PositionValue.Parse(request.Position);
        if (position.IsFailure)
        {
            return position.Error.ToProblem(HttpContext, PositionValue.Field);
        }

        var input = new UpdateTaskInput(request.HasTitle, request.Title, request.HasDescription, request.Description, position.Value);
        return Respond(await commands.UpdateAsync(new TaskItemId(taskId), expectedVersion, input, Me, clock.GetUtcNow(), cancellationToken));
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
    public async Task<IActionResult> MoveTask(
        [FromRoute] Guid taskId,
        [FromHeader(Name = IfMatchHeader.Name)] string? ifMatch,
        [FromBody] MoveTaskRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!IfMatchHeader.TryParse(ifMatch, HttpContext, out var expectedVersion, out var problem))
        {
            return problem;
        }

        var position = PositionValue.Parse(request.Position);
        if (position.IsFailure)
        {
            return position.Error.ToProblem(HttpContext, PositionValue.Field);
        }

        var input = new MoveTaskInput(request.To, position.Value, request.Score);
        return Respond(await commands.MoveAsync(new TaskItemId(taskId), expectedVersion, input, Me, clock.GetUtcNow(), cancellationToken));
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
    public async Task<IActionResult> PromoteTask(
        [FromRoute] Guid taskId,
        [FromHeader(Name = IfMatchHeader.Name)] string? ifMatch,
        [FromBody] PromoteTaskRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!IfMatchHeader.TryParse(ifMatch, HttpContext, out var expectedVersion, out var problem))
        {
            return problem;
        }

        var result = await commands.PromoteAsync(
            new TaskItemId(taskId), expectedVersion, new RefinementRoundId(request.RefinementRoundId), Me, clock.GetUtcNow(), cancellationToken);
        return Respond(result);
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
    public async Task<IActionResult> BlockTask(
        [FromRoute] Guid taskId,
        [FromHeader(Name = IfMatchHeader.Name)] string? ifMatch,
        [FromBody] BlockTaskRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!IfMatchHeader.TryParse(ifMatch, HttpContext, out var expectedVersion, out var problem))
        {
            return problem;
        }

        return Respond(await commands.BlockAsync(new TaskItemId(taskId), expectedVersion, request.Reason, Me, clock.GetUtcNow(), cancellationToken));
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
    public async Task<IActionResult> UnblockTask(
        [FromRoute] Guid taskId,
        [FromHeader(Name = IfMatchHeader.Name)] string? ifMatch,
        CancellationToken cancellationToken = default)
    {
        if (!IfMatchHeader.TryParse(ifMatch, HttpContext, out var expectedVersion, out var problem))
        {
            return problem;
        }

        return Respond(await commands.UnblockAsync(new TaskItemId(taskId), expectedVersion, Me, clock.GetUtcNow(), cancellationToken));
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
    public async Task<IActionResult> AssignTask(
        [FromRoute] Guid taskId,
        [FromHeader(Name = IfMatchHeader.Name)] string? ifMatch,
        [FromBody] AssignTaskRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!IfMatchHeader.TryParse(ifMatch, HttpContext, out var expectedVersion, out var problem))
        {
            return problem;
        }

        var assignee = Actor.Create(request.Assignee.Kind, request.Assignee.UserId is { } id ? new UserId(id) : null);
        if (assignee.IsFailure)
        {
            return assignee.Error.ToProblem(HttpContext, "assignee");
        }

        var input = new AssignTaskInput(assignee.Value, request.ContextNote, request.WorkingBranch, request.Instruction);
        var result = await commands.AssignAsync(new TaskItemId(taskId), expectedVersion, input, Me, clock.GetUtcNow(), cancellationToken);
        if (result.IsFailure)
        {
            return Respond(Result.Failure<TaskDetailReadModel>(result.Error));
        }

        // P3, C20, ADR 0040: a path that queued a pipeline run (hand-over, first assignment to the agent) answers 202 with the run
        // and its Location, like QueueAnalystRun; every other path answers 200 with the task and its ETag.
        if (result.Value.Run is { } run)
        {
            var location = $"/{ApiRoutes.Prefix}/agent-runs/{run.Id.Value}";
            Response.Headers.Location = location;
            Response.Headers.RetryAfter = "2";
            return Accepted(location, run.ToResponse());
        }

        return Respond(Result.Success(result.Value.Task));
    }
}
