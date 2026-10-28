namespace TaskPilot.Domain.Common.Ids;

public readonly record struct CheckpointId(Guid Value)
{
    public static CheckpointId New() => new(Guid.NewGuid());

    public static CheckpointId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}
