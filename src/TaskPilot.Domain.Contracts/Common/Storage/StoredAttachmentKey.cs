namespace TaskPilot.Domain.Common.Storage;

public sealed record StoredAttachmentKey(string Key, DateTimeOffset StoredAt);
