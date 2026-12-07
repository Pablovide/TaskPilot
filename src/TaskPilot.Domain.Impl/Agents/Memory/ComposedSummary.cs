using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Agents.Memory;

/// <summary>A composed run summary (C15): the body to store, its one-line headline (the body's first line) and the outcome.</summary>
public sealed record ComposedSummary(string Body, string Headline, SummaryOutcome Outcome);
