using TaskPilot.Domain.Agents.Runs;

namespace TaskPilot.Domain.Agents.Llm;

/// <summary>
/// The Reviewer stage output (P6, C9). <see cref="Outcome"/> is Pass, Bounce or Blocked (the schema never offers
/// <see cref="StageOutcome.MissingContext"/>); bounds (Rationale 1-3000, Comments 0-20) are validated by the pipeline handler.
/// </summary>
public sealed record ReviewerOutput(
    StageOutcome Outcome,
    ReviewFindingKinds Findings,
    string Rationale,
    IReadOnlyList<ReviewComment> Comments);
