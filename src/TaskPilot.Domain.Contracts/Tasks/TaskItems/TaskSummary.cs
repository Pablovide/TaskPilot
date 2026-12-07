using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tasks.TaskItems;

/// <summary>
/// A summary in the task's memory (P4, ADR 0125): one per finished pipeline run (author Agent, <see cref="RunId"/> set) or a note a
/// human added (AddTaskSummary). Append-only.
/// </summary>
public sealed class TaskSummary : Entity<TaskSummaryId>
{
    /// <summary>Maximum length of <see cref="Body"/> (C15).</summary>
    public const int BodyMaxLength = 4000;

    private TaskSummary()
    {
        Author = null!;
        Body = null!;
    }

    private TaskSummary(TaskSummaryId id, Actor author, string body, SummaryOutcome outcome, DateTimeOffset at, AgentRunId? runId)
        : base(id)
    {
        RunId = runId;
        Author = author;
        Body = body;
        Outcome = outcome;
        At = at;
    }

    public Actor Author { get; private set; }

    public string Body { get; private set; }

    public SummaryOutcome Outcome { get; private set; }

    public DateTimeOffset At { get; private set; }

    /// <summary>The pipeline run this summary closes (C15); null for a human note.</summary>
    public AgentRunId? RunId { get; private set; }

    internal static TaskSummary Create(Actor author, string body, SummaryOutcome outcome, DateTimeOffset at, AgentRunId? runId = null) =>
        new(TaskSummaryId.New(), author, body, outcome, at, runId);
}
