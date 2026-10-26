namespace TaskPilot.Api.Contracts.Tasks;

public sealed record UploadAttachmentRequest
{
    public required IFormFile File { get; init; }
}
