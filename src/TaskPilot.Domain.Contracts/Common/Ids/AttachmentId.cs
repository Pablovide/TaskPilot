namespace TaskPilot.Domain.Common.Ids;

public readonly record struct AttachmentId(Guid Value)
{
    public static AttachmentId New() => new(Guid.NewGuid());

    public static AttachmentId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}
