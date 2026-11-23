namespace TaskPilot.Infrastructure.Attachments;

/// <summary>
/// Bound from the "Attachments" section (<c>Attachments__RootPath</c>, <c>Attachments__MaxSizeBytes</c>). The Api reads the same
/// options for the request size limit, so the two limits cannot drift apart.
/// </summary>
public sealed class AttachmentOptions
{
    public const string SectionName = "Attachments";

    public const long DefaultMaxSizeBytes = 10 * 1024 * 1024;

    // DECISION: no default root in code for containers (compose sets Attachments__RootPath); when the setting is absent the
    // adapter falls back to a folder under Path.GetTempPath(), so Development and tests need no configuration.
    // Rejected: a Development-only appsettings value, which would hard-code a Windows or Linux temp path.
    public string? RootPath { get; set; }

    public long MaxSizeBytes { get; set; } = DefaultMaxSizeBytes;

    public string ResolveRootPath() =>
        Path.GetFullPath(string.IsNullOrWhiteSpace(RootPath) ? Path.Combine(Path.GetTempPath(), "taskpilot-attachments") : RootPath);
}
