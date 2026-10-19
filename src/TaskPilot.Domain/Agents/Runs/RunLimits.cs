using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Agents.Runs;

/// <summary>Loop and global caps of a pipeline run. Exceeding any of them escalates the run.</summary>
public sealed record RunLimits
{
    public const int DefaultMaxReviewCycles = 3;
    public const int DefaultMaxTestCycles = 3;

    // DECISION: the spec gives no global cap; 20 stage executions is the approved default (A-9).
    public const int DefaultMaxStageExecutions = 20;

    private RunLimits(int maxReviewCycles, int maxTestCycles, int maxStageExecutions)
    {
        MaxReviewCycles = maxReviewCycles;
        MaxTestCycles = maxTestCycles;
        MaxStageExecutions = maxStageExecutions;
    }

    public static RunLimits Default { get; } = new(DefaultMaxReviewCycles, DefaultMaxTestCycles, DefaultMaxStageExecutions);

    public int MaxReviewCycles { get; }

    public int MaxTestCycles { get; }

    public int MaxStageExecutions { get; }

    public static Result<RunLimits> Create(
        int maxReviewCycles = DefaultMaxReviewCycles,
        int maxTestCycles = DefaultMaxTestCycles,
        int maxStageExecutions = DefaultMaxStageExecutions) =>
        maxReviewCycles < 1 || maxTestCycles < 1 || maxStageExecutions < 1
            ? Result.Failure<RunLimits>(AgentErrors.RunLimitsInvalid)
            : Result.Success(new RunLimits(maxReviewCycles, maxTestCycles, maxStageExecutions));
}
