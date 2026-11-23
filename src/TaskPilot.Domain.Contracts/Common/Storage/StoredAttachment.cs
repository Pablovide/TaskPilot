namespace TaskPilot.Domain.Common.Storage;

public sealed record StoredAttachment(string StorageKey, long BytesWritten);
