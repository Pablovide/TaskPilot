namespace TaskPilot.Domain.Common.Ids;

public readonly record struct CommentId(Guid Value)
{
    public static CommentId New() => new(Guid.NewGuid());

    public static CommentId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}
