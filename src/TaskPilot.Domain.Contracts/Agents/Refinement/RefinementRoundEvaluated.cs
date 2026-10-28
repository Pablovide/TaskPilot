using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Agents.Refinement;

/// <summary>Raised when the analyst agent evaluates a round; the actor is therefore the agent.</summary>
public sealed record RefinementRoundEvaluated(
    RefinementRoundId RoundId,
    TaskItemId TaskItemId,
    RefinementOutcome Outcome,
    Actor Actor,
    DateTimeOffset OccurredAt) : IDomainEvent;
