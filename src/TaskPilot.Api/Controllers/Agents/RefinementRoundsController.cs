using Microsoft.AspNetCore.Mvc;
using TaskPilot.Api.Contracts.Agents;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Api.Http;

namespace TaskPilot.Api.Controllers.Agents;

[Produces("application/json")]
public sealed class RefinementRoundsController(RefinementQueries queries, RefinementCommands commands,
    ICurrentUser currentUser, TimeProvider clock) : ApiControllerBase
{
    /// <summary>List the refinement rounds of a task.</summary>
    /// <remarks>moscow: must; command: query; authz: ProjectAccess</remarks>
    [HttpGet("tasks/{taskId:guid}/refinement-rounds", Name = "ListRefinementRounds")]
    [ProducesResponseType<RefinementRoundList>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> ListRefinementRounds(Guid taskId, CancellationToken cancellationToken)
    {
        var result = await queries.ListAsync(TaskItemId.From(taskId), cancellationToken);
        if (result.IsFailure) return result.Error.ToProblem(HttpContext);
        var model = result.Value;
        return Ok(new RefinementRoundList(model.Items.Select(x => x.ToDto()).ToList(),
            new AnalystAvailability(model.Analyst.CanQueue, model.Analyst.Reason, model.Analyst.ActiveRunId,
                model.Analyst.RoundsUsed, model.Analyst.MaxRounds)));
    }

    /// <summary>Get one refinement round.</summary>
    /// <remarks>moscow: must; command: query; authz: ProjectAccess</remarks>
    [HttpGet("refinement-rounds/{roundId:guid}", Name = "GetRefinementRound")]
    [ProducesResponseType<RefinementRoundDto>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> GetRefinementRound(Guid roundId, CancellationToken cancellationToken)
    {
        var result = await queries.GetAsync(RefinementRoundId.From(roundId), cancellationToken);
        return result.IsFailure ? result.Error.ToProblem(HttpContext) : Ok(result.Value.ToDto());
    }

    /// <summary>Answer a refinement question.</summary>
    /// <remarks>moscow: must; command: RefinementRound.AnswerQuestion; authz: ProjectAccess</remarks>
    [HttpPost("refinement-rounds/{roundId:guid}/questions/{questionId:guid}/answer", Name = "AnswerRefinementQuestion")]
    [Consumes("application/json")]
    [ProducesResponseType<RefinementAnswerResult>(StatusCodes.Status200OK)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status409Conflict)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> AnswerRefinementQuestion(
        Guid roundId,
        Guid questionId,
        [FromBody] AnswerRefinementQuestionRequest request,
        CancellationToken cancellationToken)
    {
        var result = await commands.AnswerAsync(RefinementRoundId.From(roundId), RefinementQuestionId.From(questionId),
            currentUser.UserId, request.Body, clock.GetUtcNow(), cancellationToken);
        if (result.IsFailure) return result.Error.ToProblem(HttpContext);
        return Ok(new RefinementAnswerResult(result.Value.Round.ToDto(), result.Value.ReevaluationQueued,
            result.Value.ReevaluationNotQueuedReason, result.Value.Run?.ToResponse()));
    }

    /// <summary>Confirm or override the score of a Ready round.</summary>
    /// <remarks>moscow: must; command: RefinementRound.ConfirmScore; authz: ProjectAccess</remarks>
    [HttpPut("refinement-rounds/{roundId:guid}/confirmed-score", Name = "ConfirmRefinementScore")]
    [Consumes("application/json")]
    [ProducesResponseType<RefinementRoundDto>(StatusCodes.Status200OK)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status409Conflict)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> ConfirmRefinementScore(
        Guid roundId,
        [FromBody] ConfirmRefinementScoreRequest request,
        CancellationToken cancellationToken)
    {
        var result = await commands.ConfirmScoreAsync(RefinementRoundId.From(roundId), request.Score, currentUser.UserId,
            null, clock.GetUtcNow(), cancellationToken);
        return result.IsFailure ? result.Error.ToProblem(HttpContext) : Ok(result.Value.ToDto());
    }
}
