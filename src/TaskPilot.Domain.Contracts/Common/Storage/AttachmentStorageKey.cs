using System.Text.RegularExpressions;
using TaskPilot.Domain.Common.Ids;

namespace TaskPilot.Domain.Common.Storage;

/// <summary>
/// Storage key of an attachment: <c>{projectId}/{taskId}/{attachmentId}</c>, lowercase "D" Guid format, built only from the
/// three ids (no user-supplied segment). The original file name is metadata and never part of the key.
/// </summary>
public static partial class AttachmentStorageKey
{
    public static string Create(ProjectId projectId, TaskItemId taskId, AttachmentId attachmentId) =>
        string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"{projectId.Value:D}/{taskId.Value:D}/{attachmentId.Value:D}");

    /// <summary>True only for the exact key pattern: three lowercase "D" Guids separated by single slashes.</summary>
    public static bool IsValid(string? key) => key is not null && KeyPattern().IsMatch(key);

    [GeneratedRegex(
        @"^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}(/[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}){2}\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex KeyPattern();
}
