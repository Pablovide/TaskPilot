using TaskPilot.Domain.Agents.Llm;

namespace TaskPilot.Domain.Agents.Runtime.Abstractions;

/// <summary>
/// Everything needed to render the request of one structured call (C8): the template, the user sections, the output schema and
/// the generation settings. It is data only; <see cref="IPromptBuilder.Render"/> turns it into an <see cref="LlmRequest"/>.
/// </summary>
public sealed record PromptPlan(
    PromptTemplateId Template,
    IReadOnlyList<PromptSection> Sections,
    LlmOutputSchema OutputSchema,
    int MaxOutputTokens,
    float Temperature)
{
    /// <summary>Timeout of the calls of this plan (C16); null uses the provider's request timeout.</summary>
    public TimeSpan? Timeout { get; init; }
}
