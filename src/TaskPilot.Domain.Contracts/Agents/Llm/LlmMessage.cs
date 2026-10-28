namespace TaskPilot.Domain.Agents.Llm;

public sealed record LlmMessage(LlmMessageRole Role, string Content);
