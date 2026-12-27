using TaskPilot.Domain.Agents.Runs;

namespace TaskPilot.Domain.Agents.Pipeline;

/// <summary>
/// The call budget of a stage (C22, ADR 0162): <c>remaining * weight / sum(weights of the stages still expected)</c>, by the profile
/// of the run. Minimal: planner 30, implementer 50, reviewer 20. Full: planner 20, architect 15, implementer 40, reviewer 15,
/// tester 10. A bounce starts again at an earlier stage, so its share is rebalanced over that stage and the ones after it. The
/// helper's guard (3.6) still checks the real remainder before every call.
/// </summary>
public static class PipelineStageBudget
{
    private static readonly (PipelineStage Stage, int Weight)[] MinimalWeights =
        [(PipelineStage.Planner, 30), (PipelineStage.Implementer, 50), (PipelineStage.Reviewer, 20)];

    private static readonly (PipelineStage Stage, int Weight)[] FullWeights =
    [
        (PipelineStage.Planner, 20),
        (PipelineStage.Architect, 15),
        (PipelineStage.Implementer, 40),
        (PipelineStage.Reviewer, 15),
        (PipelineStage.Tester, 10),
    ];

    public static int Weight(PipelineStage stage, PipelineProfile profile) => Remaining(stage, profile)[0].Weight;

    /// <summary>The sum of the weights of <paramref name="stage"/> and the stages after it in the sequence of <paramref name="profile"/>.</summary>
    public static int RemainingWeight(PipelineStage stage, PipelineProfile profile) => Remaining(stage, profile).Sum(s => s.Weight);

    /// <summary>The call budget of <paramref name="stage"/>, at least 1 (the helper refuses a call that does not fit).</summary>
    public static int CallBudget(int tokenBudget, long tokensUsed, PipelineStage stage, PipelineProfile profile)
    {
        var remaining = Math.Max(0, tokenBudget - tokensUsed);
        var share = remaining * Weight(stage, profile) / RemainingWeight(stage, profile);
        return (int)Math.Clamp(share, 1, int.MaxValue);
    }

    /// <summary>The prompt part of a call budget: <c>callBudget - maxOutputTokens</c>, at least 1.</summary>
    public static int PromptBudget(int callBudget, int maxOutputTokens) => Math.Max(1, callBudget - maxOutputTokens);

    private static (PipelineStage Stage, int Weight)[] Remaining(PipelineStage stage, PipelineProfile profile)
    {
        var weights = profile switch
        {
            PipelineProfile.Minimal => MinimalWeights,
            PipelineProfile.Full => FullWeights,
            _ => throw new ArgumentOutOfRangeException(nameof(profile), profile, "Unknown pipeline profile."),
        };
        var index = Array.FindIndex(weights, s => s.Stage == stage);
        return index < 0
            ? throw new ArgumentOutOfRangeException(nameof(stage), stage, $"The {profile} pipeline has no such stage.")
            : weights[index..];
    }
}
