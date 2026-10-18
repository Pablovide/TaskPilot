namespace TaskPilot.Domain.Common.Ids;

public readonly record struct RefinementQuestionId(Guid Value)
{
    public static RefinementQuestionId New() => new(Guid.NewGuid());

    public static RefinementQuestionId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}
