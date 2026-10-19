namespace TaskPilot.Domain.Common.Ids;

public readonly record struct RefinementRoundId(Guid Value)
{
    public static RefinementRoundId New() => new(Guid.NewGuid());

    public static RefinementRoundId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}
