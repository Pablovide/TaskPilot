using TaskPilot.Domain.Agents.Runs;

namespace TaskPilot.Domain.Agents.Pipeline;

/// <summary>
/// The call budget of a stage (C22): <c>remaining * weight / sum(weights of the stages still expected in this loop)</c>, with the
/// weights planner 30, implementer 50, reviewer 20. A loop (bounce) starts again at the implementer, so its share is rebalanced
/// over implementer + reviewer only. The helper's guard (3.6) still checks the real remainder before every call.
/// </summary>
public static class PipelineStageBudget
{
    public const int PlannerWeight = 30;
    public const int ImplementerWeight = 50;
    public const int ReviewerWeight = 20;

    public static int Weight(PipelineStage stage) => stage switch
    {
        PipelineStage.Planner => PlannerWeight,
        PipelineStage.Implementer => ImplementerWeight,
        PipelineStage.Reviewer => ReviewerWeight,
        _ => throw new ArgumentOutOfRangeException(nameof(stage), stage, "The Minimal pipeline has no such stage."),
    };

    /// <summary>The sum of the weights of <paramref name="stage"/> and the stages after it in the Minimal loop.</summary>
    public static int RemainingWeight(PipelineStage stage) => stage switch
    {
        PipelineStage.Planner => PlannerWeight + ImplementerWeight + ReviewerWeight,
        PipelineStage.Implementer => ImplementerWeight + ReviewerWeight,
        PipelineStage.Reviewer => ReviewerWeight,
        _ => throw new ArgumentOutOfRangeException(nameof(stage), stage, "The Minimal pipeline has no such stage."),
    };

    /// <summary>The call budget of <paramref name="stage"/>, at least 1 (the helper refuses a call that does not fit).</summary>
    public static int CallBudget(int tokenBudget, long tokensUsed, PipelineStage stage)
    {
        var remaining = Math.Max(0, tokenBudget - tokensUsed);
        var share = remaining * Weight(stage) / RemainingWeight(stage);
        return (int)Math.Clamp(share, 1, int.MaxValue);
    }

    /// <summary>The prompt part of a call budget: <c>callBudget - maxOutputTokens</c>, at least 1.</summary>
    public static int PromptBudget(int callBudget, int maxOutputTokens) => Math.Max(1, callBudget - maxOutputTokens);
}
