using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Api.Contracts.Tasks;
using TaskPilot.Api.Http;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Tasks.Commands;
using TaskPilot.Domain.Tasks.Queries;

namespace TaskPilot.Api.Controllers.Tasks;

public sealed class CommentsController(TaskQueries queries, CommentCommands commands, ICurrentUser currentUser, TimeProvider timeProvider) : ApiControllerBase
{
    /// <summary>List the comments of a task</summary>
    /// <remarks>moscow: must; command: query; authz: ProjectAccess</remarks>
    [HttpGet("tasks/{taskId:guid}/comments", Name = "ListComments")]
    [Produces("application/json")]
    [ProducesResponseType<CursorPage<CommentDto>>(StatusCodes.Status200OK)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> ListComments(
        [FromRoute] Guid taskId,
        [FromQuery, Range(1, 200)] int limit = 50,
        [FromQuery] string? cursor = null,
        CancellationToken cancellationToken = default)
    {
        var result = await queries.ListCommentsAsync(taskId, currentUser.UserId.Value, currentUser.Role == Role.Admin, limit, cursor,
            cancellationToken);
        return result.ToActionResult(HttpContext, page =>
            Ok(new CursorPage<CommentDto>(page.Items.Select(comment => comment.ToCommentDto()).ToList(), page.NextCursor)));
    }

    /// <summary>Add a comment to a task</summary>
    /// <remarks>
    /// moscow: should; command: TaskItem.AddComment; authz: ProjectAccess.
    /// Response headers: Location.
    /// </remarks>
    [HttpPost("tasks/{taskId:guid}/comments", Name = "AddComment")]
    [Produces("application/json")]
    [ProducesResponseType<CommentDto>(StatusCodes.Status201Created)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status409Conflict)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> AddComment(
        [FromRoute] Guid taskId, [FromBody] AddCommentRequest request, CancellationToken cancellationToken = default)
    {
        var result = await commands.AddAsync(CurrentCommandUser(), new AddCommentInput(taskId, request.Body, request.ReplyTo),
            timeProvider.GetUtcNow(), cancellationToken);
        return result.ToActionResult(HttpContext, comment => Created(
            $"/api/v1/tasks/{taskId}/comments/{comment.Id}", comment.ToCommentDto()), "body");
    }

    /// <summary>Edit a comment</summary>
    /// <remarks>moscow: could; command: TaskItem.EditComment; authz: ProjectAccess</remarks>
    [HttpPatch("tasks/{taskId:guid}/comments/{commentId:guid}", Name = "EditComment")]
    [Consumes("application/merge-patch+json")]
    [Produces("application/json")]
    [ProducesResponseType<CommentDto>(StatusCodes.Status200OK)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status403Forbidden)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status409Conflict)]
    [ProblemResponse(StatusCodes.Status412PreconditionFailed)]
    [ProblemResponse(StatusCodes.Status415UnsupportedMediaType)]
    [ProblemResponse(StatusCodes.Status428PreconditionRequired)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> EditComment(
        [FromRoute] Guid taskId,
        [FromRoute] Guid commentId,
        [FromHeader(Name = IfMatchHeader.Name)] string? ifMatch,
        [FromBody] EditCommentRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!IfMatchHeader.TryParse(ifMatch, HttpContext, out var expectedVersion, out var problem))
        {
            return problem;
        }

        // DECISION: no ETag header on comment responses; the comment read model carries no task version and a second
        // query for it is not worth it, a client that needs the new version re-reads the task. Rejected: extra GetAsync.
        var result = await commands.EditAsync(CurrentCommandUser(), new EditCommentInput(taskId, commentId, request.Body, expectedVersion),
            timeProvider.GetUtcNow(), cancellationToken);
        return result.ToActionResult(HttpContext, comment => Ok(comment.ToCommentDto()), "body");
    }

    private CommandUser CurrentCommandUser() => new(currentUser.UserId, currentUser.Role == Role.Admin);
}
