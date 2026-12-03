using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace TaskPilot.Infrastructure.Git.Context;

/// <summary>
/// The delimiters of a repository context and the escaping that keeps repository text inside them (3.5b G7, ADR 0109). A context
/// is <c>&lt;repository .../&gt;</c>, one <c>&lt;tree&gt;</c> block and one <c>&lt;file path="..."&gt;</c> block per file. No
/// instruction text is added: prompts belong to the caller.
/// </summary>
internal static partial class ContextDelimiters
{
    public const string TruncatedMarker = "[truncated]";

    public const string TreeOpen = "<tree>\n";

    public const string TreeClose = "</tree>\n";

    public static string RepositoryHeader(string name, string branch, string commit) =>
        $"<repository name=\"{EscapeName(name)}\" branch=\"{EscapeName(branch)}\" commit=\"{EscapeName(commit)}\" />\n";

    /// <summary>One file block. The content is escaped here; the caller passes the raw (possibly cut) text.</summary>
    public static string FileBlock(string path, string content, bool truncated)
    {
        var block = new StringBuilder("<file path=\"").Append(EscapeName(path)).Append("\">\n");
        var escaped = EscapeContent(content);
        block.Append(escaped);
        if (escaped.Length > 0 && escaped[^1] != '\n')
        {
            block.Append('\n');
        }

        if (truncated)
        {
            block.Append(TruncatedMarker).Append('\n');
        }

        return block.Append("</file>\n").ToString();
    }

    /// <summary>
    /// Replaces the '&lt;' of anything that reads as one of the delimiters, opening or closing, in any case and with white space
    /// inside, with <c>&amp;lt;</c>. Other markup stays as written, so source code remains readable.
    /// </summary>
    // DECISION (3.5b, ADR 0109): only delimiter look-alikes are escaped. Rejected: escaping every '<', '>' and '&', which
    // costs tokens and mangles the generics and markup the agents have to read.
    public static string EscapeContent(string content) => DelimiterStart().Replace(content, "&lt;");

    /// <summary>
    /// Escapes a name from the repository (path, branch) for an attribute or a tree line: markup characters, quotes, and every
    /// character that could start a new line or reorder the text become numeric or named entities.
    /// </summary>
    public static string EscapeName(string name)
    {
        var escaped = new StringBuilder(name.Length);
        foreach (var character in name)
        {
            switch (character)
            {
                case '&':
                    escaped.Append("&amp;");
                    break;
                case '<':
                    escaped.Append("&lt;");
                    break;
                case '>':
                    escaped.Append("&gt;");
                    break;
                case '"':
                    escaped.Append("&quot;");
                    break;
                case '\'':
                    escaped.Append("&apos;");
                    break;
                default:
                    if (IsLayoutCharacter(character))
                    {
                        escaped.Append("&#x").Append(((int)character).ToString("X", CultureInfo.InvariantCulture)).Append(';');
                    }
                    else
                    {
                        escaped.Append(character);
                    }

                    break;
            }
        }

        return escaped.ToString();
    }

    private static bool IsLayoutCharacter(char character) =>
        char.IsControl(character)
        || char.GetUnicodeCategory(character) is UnicodeCategory.Format or UnicodeCategory.LineSeparator
            or UnicodeCategory.ParagraphSeparator;

    // \p{Cf} covers zero-width characters placed between '<' and the tag name.
    [GeneratedRegex(@"<(?=[\s\p{Cf}]*(?:/[\s\p{Cf}]*)?(?:file|tree|repository))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DelimiterStart();
}
