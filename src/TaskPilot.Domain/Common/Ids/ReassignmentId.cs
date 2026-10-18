namespace TaskPilot.Domain.Common.Ids;

public readonly record struct ReassignmentId(Guid Value)
{
    public static ReassignmentId New() => new(Guid.NewGuid());

    public static ReassignmentId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}
