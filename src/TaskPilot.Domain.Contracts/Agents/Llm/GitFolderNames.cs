using System.Globalization;
using System.Text;

namespace TaskPilot.Domain.Agents.Llm;

/// <summary>
/// The names that some file system treats as the folder <c>.git</c> (SA-4). A tree may hold them, but a checkout on such a system
/// would write into Git's own files. One rule for the edits of the pipeline and for the paths read from a clone.
/// </summary>
public static class GitFolderNames
{
    /// <summary>True when a segment of <paramref name="path"/> is <c>.git</c> or a look-alike of it, in any case.</summary>
    // DECISION: format characters are only ignored for this comparison. Rejected: refusing every path that has one, because names in
    // Persian or with a joined emoji need them.
    public static bool IsIn(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return path.Split('/', '\\').Any(IsGit);
    }

    private static bool IsGit(string segment)
    {
        // HFS+ ignores format characters such as a zero-width joiner.
        var visible = new StringBuilder(segment.Length);
        foreach (var rune in segment.EnumerateRunes())
        {
            if (Rune.GetUnicodeCategory(rune) != UnicodeCategory.Format)
            {
                visible.Append(rune.ToString());
            }
        }

        // NTFS: what follows ':' is a stream of the same file, final dots and spaces are dropped, and git~1 is the short name.
        var name = visible.ToString().Split(':')[0].TrimEnd('.', ' ');
        return name.Equals(".git", StringComparison.OrdinalIgnoreCase) || name.Equals("git~1", StringComparison.OrdinalIgnoreCase);
    }
}
