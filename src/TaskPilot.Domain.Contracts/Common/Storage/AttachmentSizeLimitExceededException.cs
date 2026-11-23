namespace TaskPilot.Domain.Common.Storage;

public sealed class AttachmentSizeLimitExceededException : Exception
{
    public AttachmentSizeLimitExceededException()
        : base("The attachment content exceeds the maximum allowed size.")
    {
    }

    public AttachmentSizeLimitExceededException(string message)
        : base(message)
    {
    }

    public AttachmentSizeLimitExceededException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
