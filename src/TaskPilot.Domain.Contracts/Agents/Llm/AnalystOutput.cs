using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Agents.Llm;

public sealed record AnalystOutput(IReadOnlyList<string> Questions, Score ProposedScore, bool IsReady, string Rationale);
