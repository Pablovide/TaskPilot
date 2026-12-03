using TaskPilot.Domain.Agents.Llm;

namespace TaskPilot.Domain.Agents.Runtime.Abstractions;

/// <summary>
/// Composes provider-neutral requests from named sections with per-section token budgets (R3, R4). Untrusted sections are always
/// escaped and delimited, never concatenated into instructions; token counts come from <see cref="ITokenEstimator"/>.
/// </summary>
/// <remarks>
/// 3.7 adds task memory by passing a section named <see cref="PromptSectionNames.Memory"/>; without it the builder renders the
/// reserved memory section empty, so neither this interface nor the templates change.
/// </remarks>
public interface IPromptBuilder
{
    /// <summary>Validates and freezes a plan (unique section names, positive budgets, a known template).</summary>
    PromptPlan CreatePlan(
        PromptTemplateId templateId,
        IReadOnlyList<PromptSection> sections,
        LlmOutputSchema outputSchema,
        int maxOutputTokens,
        float temperature);

    /// <summary>
    /// Renders the plan within <paramref name="maxPromptTokens"/>, shrinking sections in their <see cref="PromptSection.ShrinkOrder"/>
    /// when needed; null when it cannot fit even after shrinking (the caller escalates with
    /// <see cref="Runs.AgentRunReasons.TokenBudgetExceeded"/>). Never returns a request over the allowance.
    /// </summary>
    RenderedPrompt? Render(PromptPlan plan, int maxPromptTokens);
}
