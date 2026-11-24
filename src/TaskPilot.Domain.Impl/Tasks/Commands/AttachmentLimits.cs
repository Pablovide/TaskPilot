namespace TaskPilot.Domain.Tasks.Commands;

/// <summary>
/// The upload size limit the attachment service hands to storage and to <c>TaskItem.AddAttachment</c>. The Domain assemblies cannot
/// read configuration: the Api registers it from <c>Attachments:MaxSizeBytes</c>, the one place the value is read (C12).
/// </summary>
public sealed record AttachmentLimits(long MaxSizeBytes);
