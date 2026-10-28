namespace TaskPilot.Domain.Common.Ids;

public readonly record struct AgentRunId(Guid Value)
{
    public static AgentRunId New() => new(Guid.NewGuid());

    public static AgentRunId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}
