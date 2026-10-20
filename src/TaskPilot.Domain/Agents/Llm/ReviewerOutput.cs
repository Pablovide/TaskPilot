using TaskPilot.Domain.Agents.Runs;

namespace TaskPilot.Domain.Agents.Llm;

public sealed record ReviewerOutput(StageOutcome Outcome, ReviewFindingKinds Findings, string Rationale);
