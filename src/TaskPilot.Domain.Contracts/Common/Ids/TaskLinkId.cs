namespace TaskPilot.Domain.Common.Ids;

public readonly record struct TaskLinkId(Guid Value)
{
    public static TaskLinkId New() => new(Guid.NewGuid());

    public static TaskLinkId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}
