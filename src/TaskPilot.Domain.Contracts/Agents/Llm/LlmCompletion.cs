using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Agents.Llm;

/// <summary>A successful structured completion. <paramref name="ReportedCostUsd"/> is the provider's own cost estimate, when it gives one (ADR 0147). <paramref name="UsageEstimated"/> is true when the adapter estimated the usage (characters / 4) because the provider omitted it.</summary>
public sealed record LlmCompletion<T>(T Value, string RawText, TokenUsage Usage, string Model, bool UsageEstimated = false, decimal? ReportedCostUsd = null);
