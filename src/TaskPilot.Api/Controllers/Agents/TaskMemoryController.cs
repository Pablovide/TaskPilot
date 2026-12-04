using Microsoft.AspNetCore.Mvc;
using TaskPilot.Api.Contracts.Agents;
using TaskPilot.Api.Contracts.Common;

namespace TaskPilot.Api.Controllers.Agents;

[Produces("application/json")]
public sealed class TaskMemoryController : ApiControllerBase
{
    /// <summary>List the memory checkpoints of a task.</summary>
    /// <remarks>moscow: should; command: query; authz: ProjectAccess</remarks>
    [HttpGet("tasks/{taskId:guid}/checkpoints", Name = "ListTaskCheckpoints")]
    [ProducesResponseType<CheckpointList>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<CheckpointList> ListTaskCheckpoints(Guid taskId)
    {
        return NotImplementedYet();
    }

    /// <summary>Add a checkpoint to the task memory.</summary>
    /// <remarks>moscow: should; command: TaskItem.AddCheckpoint; authz: ProjectAccess</remarks>
    [HttpPost("tasks/{taskId:guid}/checkpoints", Name = "AddTaskCheckpoint")]
    [Consumes("application/json")]
    [ProducesResponseType<CheckpointDto>(StatusCodes.Status201Created)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<CheckpointDto> AddTaskCheckpoint(Guid taskId, [FromBody] AddCheckpointRequest request)
    {
        return NotImplementedYet();
    }

    /// <summary>List the summaries of a task.</summary>
    /// <remarks>moscow: should; command: query; authz: ProjectAccess</remarks>
    [HttpGet("tasks/{taskId:guid}/summaries", Name = "ListTaskSummaries")]
    [ProducesResponseType<CursorPage<TaskSummaryDto>>(StatusCodes.Status200OK)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<CursorPage<TaskSummaryDto>> ListTaskSummaries(
        Guid taskId,
        [FromQuery, System.ComponentModel.DataAnnotations.Range(1, 200)] int limit = 50,
        [FromQuery] string? cursor = null)
    {
        return NotImplementedYet();
    }

    /// <summary>Add a summary to the task memory.</summary>
    /// <remarks>moscow: should; command: TaskItem.AddSummary; authz: ProjectAccess</remarks>
    [HttpPost("tasks/{taskId:guid}/summaries", Name = "AddTaskSummary")]
    [Consumes("application/json")]
    [ProducesResponseType<TaskSummaryDto>(StatusCodes.Status201Created)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<TaskSummaryDto> AddTaskSummary(Guid taskId, [FromBody] AddTaskSummaryRequest request)
    {
        return NotImplementedYet();
    }
}
