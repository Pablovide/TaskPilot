namespace TaskPilot.Domain.Tasks.Queries;

/// <summary>Attachment metadata with the uploader's display name; the storage key is never part of a read model.</summary>
public sealed record AttachmentReadModel(Guid Id, Guid TaskId, string FileName, string ContentType, long SizeBytes,
    Guid UploadedBy, string UploaderDisplayName, DateTimeOffset UploadedAt);
