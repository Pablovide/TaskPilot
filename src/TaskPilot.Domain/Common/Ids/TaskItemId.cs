namespace TaskPilot.Domain.Common.Ids;

public readonly record struct TaskItemId(Guid Value)
{
    public static TaskItemId New() => new(Guid.NewGuid());

    public static TaskItemId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}
