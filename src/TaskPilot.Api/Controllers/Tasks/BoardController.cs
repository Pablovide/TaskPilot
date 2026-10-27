using Microsoft.AspNetCore.Mvc;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Api.Contracts.Tasks;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Tasks.Queries;
using TaskPilot.Domain.Common.ValueObjects;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Api.Controllers.Tasks;

public sealed class BoardController : ApiControllerBase
{
    private readonly BoardQueries _queries;
    private readonly ICurrentUser _currentUser;

    public BoardController(BoardQueries queries, ICurrentUser currentUser)
    {
        _queries = queries;
        _currentUser = currentUser;
    }
    /// <summary>Get the board of a project</summary>
    /// <remarks>moscow: must; command: query; authz: ProjectAccess</remarks>
    [HttpGet("projects/{projectId:guid}/board", Name = "GetBoard")]
    [Produces("application/json")]
    [ProducesResponseType<Board>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<Board>> GetBoard([FromRoute] Guid projectId, CancellationToken cancellationToken = default)
    {
        var result = await _queries.GetAsync(projectId, _currentUser.UserId.Value, _currentUser.Role == Role.Admin, cancellationToken);
        if (result.IsFailure) return NotFound(new ApiProblem
        {
            Type = "about:blank",
            Title = "Not Found",
            Status = 404,
            Code = "Common.NotFound",
            TraceId = HttpContext.TraceIdentifier
        });
        var model = result.Value;
        return Ok(new Board(model.ProjectId, model.Columns.Select(column => new BoardColumn(column.Status,
            column.Tasks.Select(task => new TaskCard(task.Id, task.Key, task.Number, task.Title, task.Status, (double)task.Position,
                new ActorDto(task.ReporterKind, task.ReporterId), task.AssigneeKind is null ? null : new ActorDto(task.AssigneeKind.Value, task.AssigneeId),
                task.Score, task.IsBlocked ? new BlockInfo(task.BlockedReason ?? string.Empty, task.BlockedAt ?? task.UpdatedAt) : null,
                task.UpdatedAt, task.Version, task.CommentCount, task.AttachmentCount, task.AssigneeDisplayName)).ToList())).ToList(),
            model.ProjectName, model.ProjectKey));
    }
}
