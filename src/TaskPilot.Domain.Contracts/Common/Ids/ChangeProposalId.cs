namespace TaskPilot.Domain.Common.Ids;

public readonly record struct ChangeProposalId(Guid Value)
{
    public static ChangeProposalId New() => new(Guid.NewGuid());

    public static ChangeProposalId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}
