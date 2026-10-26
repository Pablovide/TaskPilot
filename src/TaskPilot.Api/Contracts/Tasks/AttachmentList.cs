namespace TaskPilot.Api.Contracts.Tasks;

public sealed record AttachmentList(IReadOnlyList<AttachmentDto> Items);
