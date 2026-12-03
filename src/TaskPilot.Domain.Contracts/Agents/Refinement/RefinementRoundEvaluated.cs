using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Agents.Refinement;

/// <summary>
/// Raised when the analyst agent evaluates a round; the actor is therefore the agent. It carries what the activity entry
/// RefinementEvaluated records (C16) so the handler needs no extra read: the round number, the latest proposed score, the
/// confirmed score (set only when Ready) and the number of questions of the round.
/// </summary>
public sealed record RefinementRoundEvaluated(
    RefinementRoundId RoundId,
    TaskItemId TaskItemId,
    int RoundNumber,
    RefinementOutcome Outcome,
    Score ProposedScore,
    Score? ConfirmedScore,
    int QuestionCount,
    Actor Actor,
    DateTimeOffset OccurredAt) : IDomainEvent;
