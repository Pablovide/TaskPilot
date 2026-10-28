namespace TaskPilot.Domain.Common.Ids;

public readonly record struct RepositoryLinkId(Guid Value)
{
    public static RepositoryLinkId New() => new(Guid.NewGuid());

    public static RepositoryLinkId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}
