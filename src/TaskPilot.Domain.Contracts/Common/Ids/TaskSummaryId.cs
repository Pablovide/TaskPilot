namespace TaskPilot.Domain.Common.Ids;

public readonly record struct TaskSummaryId(Guid Value)
{
    public static TaskSummaryId New() => new(Guid.NewGuid());

    public static TaskSummaryId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}
