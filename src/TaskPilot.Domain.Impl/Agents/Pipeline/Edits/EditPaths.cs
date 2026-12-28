using TaskPilot.Domain.Agents.Llm;

namespace TaskPilot.Domain.Agents.Pipeline.Edits;

/// <summary>
/// The syntax rules of a repository path the pipeline accepts from the model (P6): relative, <c>/</c> separators, no empty,
/// <c>.</c> or <c>..</c> segment, nothing under <c>.git/</c> or a look-alike of it, no control character. The clone-side rules (exclusions, size, binary)
/// come from <c>IRepositoryFileReader</c>; nothing here touches Git.
/// </summary>
public static class EditPaths
{
    /// <summary>Longest path accepted (Git itself allows more; a model path longer than this is a mistake).</summary>
    public const int MaxLength = 400;

    /// <summary>Null when <paramref name="path"/> is a valid repository-relative path, else the broken rule (fixed text).</summary>
    public static string? Check(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return "the path is empty";
        }

        if (path.Length > MaxLength)
        {
            return $"the path is longer than {MaxLength} characters";
        }

        if (path.Any(char.IsControl))
        {
            return "the path contains control characters";
        }

        if (path.Contains('\\', StringComparison.Ordinal))
        {
            return "the path must use '/' separators";
        }

        if (path[0] == '/' || (path.Length > 1 && char.IsAsciiLetter(path[0]) && path[1] == ':'))
        {
            return "the path must be relative to the repository root";
        }

        var segments = path.Split('/');
        if (segments.Any(s => s.Length == 0 || s == "." || s == ".."))
        {
            return "the path must not contain empty, '.' or '..' segments";
        }

        // DECISION: '.git' is refused as any segment, case-insensitive (a nested repository or a case-insensitive file system
        // would still reach Git metadata). Rejected: only the first segment.
        return segments.Any(s => s.Equals(".git", StringComparison.OrdinalIgnoreCase)) ? "the path must not point into .git/"
            : GitFolderNames.IsIn(path) ? "the path has a name that some systems read as .git; use another name"
            : null;
    }

    /// <summary>A path as it may appear in a retry message: control characters dropped, at most 200 characters.</summary>
    public static string Display(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return "(empty)";
        }

        var clean = new string([.. path.Where(c => !char.IsControl(c))]);
        return clean.Length <= 200 ? clean : clean[..200] + "...";
    }
}
