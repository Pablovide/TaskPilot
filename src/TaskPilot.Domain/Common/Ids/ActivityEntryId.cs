namespace TaskPilot.Domain.Common.Ids;

public readonly record struct ActivityEntryId(Guid Value)
{
    public static ActivityEntryId New() => new(Guid.NewGuid());

    public static ActivityEntryId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}
