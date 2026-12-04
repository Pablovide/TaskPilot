using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Agents.Runs;

public sealed class StageExecution : Entity<StageExecutionId>
{
    private StageExecution()
    {
        Output = string.Empty;
        TokenUsage = TokenUsage.Zero;
    }

    private StageExecution(
        PipelineStage stage,
        int cycle,
        string output,
        StageOutcome outcome,
        ReviewFindingKinds findings,
        TokenUsage tokenUsage,
        DateTimeOffset at,
        string? promptTemplate)
        : base(StageExecutionId.New())
    {
        PromptTemplate = promptTemplate;
        Stage = stage;
        Cycle = cycle;
        Output = output;
        Outcome = outcome;
        Findings = findings;
        TokenUsage = tokenUsage;
        At = at;
    }

    public PipelineStage Stage { get; private set; }

    /// <summary>1-based iteration number of this stage kind.</summary>
    public int Cycle { get; private set; }

    public string Output { get; private set; }

    public StageOutcome Outcome { get; private set; }

    public ReviewFindingKinds Findings { get; private set; }

    public TokenUsage TokenUsage { get; private set; }

    public DateTimeOffset At { get; private set; }

    /// <summary>The versioned prompt template of the stage call (C6), for example <c>planner.v1</c>; null when not recorded.</summary>
    public string? PromptTemplate { get; private set; }

    internal static StageExecution Create(
        PipelineStage stage,
        int cycle,
        string output,
        StageOutcome outcome,
        ReviewFindingKinds findings,
        TokenUsage tokenUsage,
        DateTimeOffset at,
        string? promptTemplate = null) =>
        new(stage, cycle, output, outcome, findings, tokenUsage, at, promptTemplate);
}
