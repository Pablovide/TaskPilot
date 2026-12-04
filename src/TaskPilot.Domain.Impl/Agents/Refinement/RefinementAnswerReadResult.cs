using TaskPilot.Domain.Agents.Runs;

namespace TaskPilot.Domain.Agents.Refinement;

public sealed record RefinementAnswerReadResult(RefinementRound Round, bool ReevaluationQueued,
    string? ReevaluationNotQueuedReason, AgentRun? Run);
