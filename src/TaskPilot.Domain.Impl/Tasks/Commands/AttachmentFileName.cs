namespace TaskPilot.Domain.Tasks.Commands;

/// <summary>
/// Pure sanitiser of the display name of an uploaded file (A5, C12). The name is metadata only (the storage key never contains it);
/// this keeps it safe and short for lists and headers.
/// </summary>
public static class AttachmentFileName
{
    public const int MaxLength = 255;

    // An extension longer than this is not treated as one when a long name is cut (keeps the cut predictable).
    private const int MaxKeptExtensionLength = 32;

    private static readonly char[] Separators = ['/', '\\'];

    /// <summary>
    /// Strips directory parts (both slash kinds), control characters and surrounding white space, then cuts to
    /// <see cref="MaxLength"/> characters keeping the extension. Returns <c>null</c> when nothing usable remains (empty, or only dots).
    /// </summary>
    public static string? Sanitise(string? fileName)
    {
        if (string.IsNullOrEmpty(fileName))
        {
            return null;
        }

        var lastSeparator = fileName.LastIndexOfAny(Separators);
        var name = lastSeparator >= 0 ? fileName[(lastSeparator + 1)..] : fileName;
        name = string.Concat(name.Where(c => !char.IsControl(c))).Trim();

        if (name.Length == 0 || name.All(c => c == '.'))
        {
            return null;
        }

        return name.Length <= MaxLength ? name : Cut(name);
    }

    private static string? Cut(string name)
    {
        var dot = name.LastIndexOf('.');
        var extension = dot > 0 && name.Length - dot <= MaxKeptExtensionLength ? name[dot..] : string.Empty;
        var stem = name[..(MaxLength - extension.Length)];
        if (stem.Length > 0 && char.IsHighSurrogate(stem[^1]))
        {
            stem = stem[..^1];
        }

        var cut = (stem.TrimEnd() + extension).Trim();
        return cut.Length == 0 ? null : cut;
    }
}
