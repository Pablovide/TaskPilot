namespace TaskPilot.Domain.Common.Ids;

public readonly record struct StageExecutionId(Guid Value)
{
    public static StageExecutionId New() => new(Guid.NewGuid());

    public static StageExecutionId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}
