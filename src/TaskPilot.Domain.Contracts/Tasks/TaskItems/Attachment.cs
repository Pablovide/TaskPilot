using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;

namespace TaskPilot.Domain.Tasks.TaskItems;

public sealed class Attachment : Entity<AttachmentId>
{
    private Attachment()
    {
        FileName = null!;
        ContentType = null!;
        StorageKey = null!;
    }

    private Attachment(
        AttachmentId id,
        string fileName,
        string contentType,
        long sizeBytes,
        string storageKey,
        UserId uploadedBy,
        DateTimeOffset uploadedAt)
        : base(id)
    {
        FileName = fileName;
        ContentType = contentType;
        SizeBytes = sizeBytes;
        StorageKey = storageKey;
        UploadedBy = uploadedBy;
        UploadedAt = uploadedAt;
    }

    public string FileName { get; private set; }

    public string ContentType { get; private set; }

    public long SizeBytes { get; private set; }

    public string StorageKey { get; private set; }

    public UserId UploadedBy { get; private set; }

    public DateTimeOffset UploadedAt { get; private set; }

    internal static Attachment Create(
        AttachmentId id,
        string fileName,
        string contentType,
        long sizeBytes,
        string storageKey,
        UserId uploadedBy,
        DateTimeOffset uploadedAt) =>
        new(id, fileName, contentType, sizeBytes, storageKey, uploadedBy, uploadedAt);
}
