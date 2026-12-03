using Microsoft.AspNetCore.Mvc;
using TaskPilot.Api.Contracts.Agents;
using TaskPilot.Api.Contracts.Common;

namespace TaskPilot.Api.Controllers.Agents;

[Produces("application/json")]
public sealed class RefinementRoundsController : ApiControllerBase
{
    /// <summary>List the refinement rounds of a task.</summary>
    /// <remarks>moscow: must; command: query; authz: ProjectAccess</remarks>
    [HttpGet("tasks/{taskId:guid}/refinement-rounds", Name = "ListRefinementRounds")]
    [ProducesResponseType<RefinementRoundList>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<RefinementRoundList> ListRefinementRounds(Guid taskId)
    {
        return NotImplementedYet();
    }

    /// <summary>Get one refinement round.</summary>
    /// <remarks>moscow: must; command: query; authz: ProjectAccess</remarks>
    [HttpGet("refinement-rounds/{roundId:guid}", Name = "GetRefinementRound")]
    [ProducesResponseType<RefinementRoundDto>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<RefinementRoundDto> GetRefinementRound(Guid roundId)
    {
        return NotImplementedYet();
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
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<RefinementAnswerResult> AnswerRefinementQuestion(
        Guid roundId,
        Guid questionId,
        [FromBody] AnswerRefinementQuestionRequest request)
    {
        return NotImplementedYet();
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
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<RefinementRoundDto> ConfirmRefinementScore(
        Guid roundId,
        [FromBody] ConfirmRefinementScoreRequest request)
    {
        return NotImplementedYet();
    }
}
