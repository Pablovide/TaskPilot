using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Agents.Llm;

public sealed record LlmCompletion<T>(T Value, string RawText, TokenUsage Usage, string Model);
