using Microsoft.AspNetCore.Mvc;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Api.Contracts.Tasks;
using TaskPilot.Api.Http;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Tasks.Commands;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Api.Controllers.Tasks;

public sealed class LinksController(LinkCommands commands, ICurrentUser currentUser, TimeProvider timeProvider) : ApiControllerBase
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
    public async Task<IActionResult> AddLink(
        [FromRoute] Guid taskId, [FromBody] AddLinkRequest request, CancellationToken cancellationToken = default)
    {
        if (request.LinkType is { } linkType && !Enum.IsDefined(linkType))
        {
            var errors = new Dictionary<string, string[]> { ["linkType"] = ["Unknown link type."] };
            return new ProblemObjectResult(ProblemResponses.Create(
                HttpContext, StatusCodes.Status400BadRequest, ProblemResponses.ValidationCode, "Validation failed", errors));
        }

        var result = await commands.AddAsync(CurrentCommandUser(), new AddLinkInput(taskId, request.TargetTaskId, request.LinkType),
            timeProvider.GetUtcNow(), cancellationToken);
        return result.ToActionResult(HttpContext, link => Created(
            $"/api/v1/tasks/{taskId}/links/{link.Id}", link.ToTaskLinkDto()), "targetTaskId");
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
    public async Task<IActionResult> RemoveLink(
        [FromRoute] Guid taskId,
        [FromRoute] Guid linkId,
        [FromHeader(Name = IfMatchHeader.Name)] string? ifMatch,
        CancellationToken cancellationToken = default)
    {
        if (!IfMatchHeader.TryParse(ifMatch, HttpContext, out var expectedVersion, out var problem))
        {
            return problem;
        }

        var result = await commands.RemoveAsync(
            CurrentCommandUser(), new RemoveLinkInput(taskId, linkId, expectedVersion), timeProvider.GetUtcNow(), cancellationToken);
        return result.ToActionResult(HttpContext, NoContent);
    }

    private CommandUser CurrentCommandUser() => new(currentUser.UserId, currentUser.Role == Role.Admin);
}
