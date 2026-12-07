namespace TaskPilot.Domain.Agents.Llm;

public sealed record LlmRequest(
    string SystemPrompt,
    IReadOnlyList<LlmMessage> Messages,
    LlmOutputSchema OutputSchema,
    int MaxOutputTokens,
    float Temperature)
{
    /// <summary>Timeout of this call (C16); null uses the provider's request timeout.</summary>
    public TimeSpan? Timeout { get; init; }
}
