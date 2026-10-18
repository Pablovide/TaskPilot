using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tasks.TaskItems;

public sealed class TaskSummary : Entity<TaskSummaryId>
{
    private TaskSummary()
    {
        Author = null!;
        Body = null!;
    }

    private TaskSummary(TaskSummaryId id, Actor author, string body, SummaryOutcome outcome, DateTimeOffset at)
        : base(id)
    {
        Author = author;
        Body = body;
        Outcome = outcome;
        At = at;
    }

    public Actor Author { get; private set; }

    public string Body { get; private set; }

    public SummaryOutcome Outcome { get; private set; }

    public DateTimeOffset At { get; private set; }

    internal static TaskSummary Create(Actor author, string body, SummaryOutcome outcome, DateTimeOffset at) =>
        new(TaskSummaryId.New(), author, body, outcome, at);
}
