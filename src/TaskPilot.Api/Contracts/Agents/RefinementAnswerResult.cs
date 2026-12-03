namespace TaskPilot.Api.Contracts.Agents;

/// <summary>
/// AnswerRefinementQuestion response (task 3.6, C15): the updated round and whether the answer re-queued the analyst.
/// <c>ReevaluationNotQueuedReason</c> is the pre-check code (contract enum <c>AnalystQueueBlocker</c>) when the last answer
/// could not queue the re-evaluation; <c>Run</c> is the queued run when it could.
/// </summary>
public sealed record RefinementAnswerResult(
    RefinementRoundDto Round,
    bool ReevaluationQueued,
    string? ReevaluationNotQueuedReason,
    AgentRunResponse? Run);
