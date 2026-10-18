using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Common.ValueObjects;

/// <summary>
/// Proof that a refinement round finished as Ready, handed to the task so Tasks never references Agents.
/// </summary>
public sealed record ReadyRefinement
{
    internal ReadyRefinement(RefinementRoundId roundId, TaskItemId taskItemId, Score confirmedScore)
    {
        RoundId = roundId;
        TaskItemId = taskItemId;
        ConfirmedScore = confirmedScore;
    }

    public RefinementRoundId RoundId { get; }

    public TaskItemId TaskItemId { get; }

    public Score ConfirmedScore { get; }

    // DECISION: A-5 wanted this reachable only through RefinementRound.ToReadyRefinement(), but Agents
    // shares this assembly, so internal alone cannot hide it from other callers. This public factory is
    // for RefinementRound.ToReadyRefinement() only; Application code must not call it.
    public static Result<ReadyRefinement> Create(RefinementRoundId roundId, TaskItemId taskItemId, Score confirmedScore) =>
        roundId.Value == Guid.Empty || taskItemId.Value == Guid.Empty || confirmedScore.Value == 0
            ? Result.Failure<ReadyRefinement>(CommonErrors.ReadyRefinementInvalid)
            : Result.Success(new ReadyRefinement(roundId, taskItemId, confirmedScore));
}
