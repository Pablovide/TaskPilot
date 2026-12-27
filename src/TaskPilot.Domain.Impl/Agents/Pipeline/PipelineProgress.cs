using System.Text.Json;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Llm.Schemas;
using TaskPilot.Domain.Agents.Runs;

namespace TaskPilot.Domain.Agents.Pipeline;

/// <summary>
/// What a pipeline run knows at any point, as a function of its recorded stages only (C4, C5, ADR 0163). A fresh execution adds each
/// stage as it is recorded and a resumed one reads them from the run, so both give the next stage the same inputs.
/// </summary>
internal sealed class PipelineProgress(PipelineProfile profile)
{
    private readonly List<Entry> _stages = [];

    public PlannerOutput? Plan => Last<PlannerOutput>(PipelineStage.Planner);

    /// <summary>The last architect output; null in Minimal and before the architect ran.</summary>
    public ArchitectOutput? Design => Last<ArchitectOutput>(PipelineStage.Architect);

    public ImplementerOutput? Implementation => Last<ImplementerOutput>(PipelineStage.Implementer);

    public TesterOutput? Validation => Last<TesterOutput>(PipelineStage.Tester);

    /// <summary>
    /// The output (<see cref="ReviewerOutput"/> or <see cref="TesterOutput"/>) of the last reviewer or tester stage when it bounced and
    /// no implementer stage followed it. An architect stage in between does not clear it.
    /// </summary>
    public object? Feedback => PendingBounce?.Output;

    /// <summary>
    /// The tester's bounce the next reviewer checks: exactly one implementer stage and no review followed it. After that review it is
    /// gone, so the next tester judges the whole change again.
    /// </summary>
    public TesterOutput? FeedbackForReviewer => ReviewedBounce?.Output as TesterOutput;

    private Entry? PendingBounce
    {
        get
        {
            var index = _stages.FindLastIndex(s => s.Stage is PipelineStage.Reviewer or PipelineStage.Tester);
            return index >= 0 && _stages[index].Outcome == StageOutcome.Bounce && CountAfter(index, PipelineStage.Implementer) == 0
                ? _stages[index]
                : null;
        }
    }

    private Entry? ReviewedBounce
    {
        get
        {
            var index = _stages.FindLastIndex(s => s.Stage == PipelineStage.Tester);
            return index >= 0 && _stages[index].Outcome == StageOutcome.Bounce
                && CountAfter(index, PipelineStage.Implementer) == 1 && CountAfter(index, PipelineStage.Reviewer) == 0
                ? _stages[index]
                : null;
        }
    }

    public static PipelineProgress From(AgentRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        var progress = new PipelineProgress(run.Limits.Profile);
        foreach (var stage in run.Stages)
        {
            progress.Add(stage.Stage, stage.Outcome, Read(stage));
        }

        return progress;
    }

    /// <summary>Adds a recorded stage; a null <paramref name="output"/> is one that cannot be read.</summary>
    public void Add(PipelineStage stage, StageOutcome outcome, object? output) => _stages.Add(new Entry(stage, outcome, output));

    public int CycleOf(PipelineStage stage) => _stages.Count(s => s.Stage == stage);

    /// <summary>Whether everything <paramref name="next"/> (null: the proposal) needs can be read; nothing recorded runs again to repair it.</summary>
    public bool CanRun(PipelineStage? next)
    {
        if (_stages.Count == 0 || next == PipelineStage.Planner)
        {
            return _stages.Count == 0 && next == PipelineStage.Planner;
        }

        if (Plan is null)
        {
            return false;
        }

        if (profile == PipelineProfile.Minimal)
        {
            return next == PipelineStage.Implementer || Implementation is not null;
        }

        // After a bounce the architect and the implementer also get the previous design, the rejected edits and the feedback.
        var bounced = PendingBounce is not null;
        return next switch
        {
            PipelineStage.Architect => !bounced || (Design is not null && Implementation is not null && Feedback is not null),
            PipelineStage.Implementer => Design is not null && (!bounced || (Implementation is not null && Feedback is not null)),
            PipelineStage.Reviewer => Design is not null && Implementation is not null
                && (ReviewedBounce is null || FeedbackForReviewer is not null),
            PipelineStage.Tester => Design is not null && Implementation is not null,
            null => Design is not null && Implementation is not null && Validation is not null,
            _ => false,
        };
    }

    private int CountAfter(int index, PipelineStage stage) => _stages.Skip(index + 1).Count(s => s.Stage == stage);

    private T? Last<T>(PipelineStage stage)
        where T : class => _stages.FindLast(s => s.Stage == stage)?.Output as T;

    private static object? Read(StageExecution stage)
    {
        try
        {
            return stage.Stage switch
            {
                PipelineStage.Planner => Parse<PlannerOutput>(stage),
                PipelineStage.Architect => Parse<ArchitectOutput>(stage) is { } design
                    && PipelineOutputValidator.Architect(design) is null ? design : null,
                PipelineStage.Implementer => Parse<ImplementerOutput>(stage),
                PipelineStage.Reviewer => Parse<ReviewerOutput>(stage),
                PipelineStage.Tester => Parse<TesterOutput>(stage) is { } validation
                    && PipelineOutputValidator.Tester(validation) is null ? validation : null,
                _ => null,
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static T? Parse<T>(StageExecution stage)
        where T : class => JsonSerializer.Deserialize<T>(stage.Output, LlmJson.Options);

    private sealed record Entry(PipelineStage Stage, StageOutcome Outcome, object? Output);
}
