using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Agents.Runs;

/// <summary>Loop and global caps of a pipeline run. Exceeding any of them escalates the run.</summary>
public sealed record RunLimits
{
    public const int DefaultMaxReviewCycles = 3;
    public const int DefaultMaxTestCycles = 3;

    // DECISION: the spec gives no global cap; 20 stage executions is the approved default (A-9).
    public const int DefaultMaxStageExecutions = 20;

    public const int DefaultMaxAttempts = 3;

    private RunLimits(int maxReviewCycles, int maxTestCycles, int maxStageExecutions, int maxAttempts, PipelineProfile profile)
    {
        MaxReviewCycles = maxReviewCycles;
        MaxTestCycles = maxTestCycles;
        MaxStageExecutions = maxStageExecutions;
        MaxAttempts = maxAttempts;
        Profile = profile;
    }

    /// <summary>The default caps with the <see cref="PipelineProfile.Minimal"/> profile (C3).</summary>
    public static RunLimits Default { get; } =
        new(DefaultMaxReviewCycles, DefaultMaxTestCycles, DefaultMaxStageExecutions, DefaultMaxAttempts, PipelineProfile.Minimal);

    public int MaxReviewCycles { get; }

    public int MaxTestCycles { get; }

    public int MaxStageExecutions { get; }

    /// <summary>How many times a run may be started before an interruption fails it.</summary>
    public int MaxAttempts { get; }

    /// <summary>The stage sequence of a pipeline run (C3); ignored by Analyst runs.</summary>
    public PipelineProfile Profile { get; }

    public static Result<RunLimits> Create(
        int maxReviewCycles = DefaultMaxReviewCycles,
        int maxTestCycles = DefaultMaxTestCycles,
        int maxStageExecutions = DefaultMaxStageExecutions,
        int maxAttempts = DefaultMaxAttempts,
        PipelineProfile profile = PipelineProfile.Minimal)
    {
        if (!Enum.IsDefined(profile))
        {
            throw new ArgumentOutOfRangeException(nameof(profile), profile, "Unknown pipeline profile.");
        }

        return maxReviewCycles < 1 || maxTestCycles < 1 || maxStageExecutions < 1 || maxAttempts < 1
            ? Result.Failure<RunLimits>(AgentErrors.RunLimitsInvalid)
            : Result.Success(new RunLimits(maxReviewCycles, maxTestCycles, maxStageExecutions, maxAttempts, profile));
    }
}
