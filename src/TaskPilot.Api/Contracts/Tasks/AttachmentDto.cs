namespace TaskPilot.Api.Contracts.Tasks;

/// <summary>Attachment metadata; the storage key is never returned.</summary>
public sealed record AttachmentDto(
    Guid Id,
    Guid TaskId,
    string FileName,
    string ContentType,
    long SizeBytes,
    Guid UploadedBy,
    DateTimeOffset UploadedAt,
    string UploaderDisplayName);
