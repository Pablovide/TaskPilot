using System.ComponentModel.DataAnnotations;
using TaskPilot.Domain.Agents.Refinement;

namespace TaskPilot.Api.Contracts.Agents;

/// <summary>Refinement round with the analyst output. <c>IsReady</c> is true when the outcome is Ready.</summary>
public sealed record RefinementRoundDto(
    Guid Id,
    Guid TaskId,
    [property: Range(1, 10)] int RoundNumber,
    [property: Range(1, 13)] int ProposedScore,
    [property: Range(1, 13)] int? ConfirmedScore,
    RefinementOutcome Outcome,
    bool IsReady,
    DateTimeOffset CreatedAt,
    DateTimeOffset? EvaluatedAt,
    IReadOnlyList<RefinementQuestionDto> Questions,
    [property: StringLength(2000)] string Rationale,
    [property: StringLength(2000)] string? EvaluationRationale,
    Guid? ProducedByRunId,
    Guid? EvaluatedByRunId);
