namespace TaskPilot.Domain.Agents.Llm;

public sealed record LlmRequest(
    string SystemPrompt,
    IReadOnlyList<LlmMessage> Messages,
    LlmOutputSchema OutputSchema,
    int MaxOutputTokens,
    float Temperature);
