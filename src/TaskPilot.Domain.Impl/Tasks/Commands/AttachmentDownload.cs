namespace TaskPilot.Domain.Tasks.Commands;

/// <summary>The content of a downloadable attachment: the open stream plus the metadata the response headers need.</summary>
public sealed record AttachmentDownload(Stream Content, string FileName, string ContentType, long SizeBytes);
