namespace TaskPilot.Domain.Common.Ids;

public readonly record struct AgentDeliveryId(Guid Value)
{
    public static AgentDeliveryId New() => new(Guid.NewGuid());

    public static AgentDeliveryId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}
