using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Agents.Runtime;

/// <summary>
/// One attempt's run-row write (C3, C6, C8): the prompt template id, the attempt's usage, model and reported cost (null when the provider
/// reported none) and when it was spent. The helper has already applied it to the run it was given; the commit applies the
/// same change to the stored row (<c>RecordPromptTemplate</c>, then <c>AddUsage</c>, which escalates an overrun the same way).
/// </summary>
public sealed record RunUsageCommit(string PromptTemplate, TokenUsage? Usage, string? Model, DateTimeOffset At, decimal? ReportedCostUsd = null);
