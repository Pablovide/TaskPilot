using TaskPilot.Domain.Agents.Runs;

namespace TaskPilot.Domain.Agents.Llm;

public sealed record TesterOutput(StageOutcome Outcome, string TestSummary);
