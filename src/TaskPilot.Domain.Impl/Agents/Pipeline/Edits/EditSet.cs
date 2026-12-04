using System.Globalization;
using System.Text;
using TaskPilot.Domain.Agents.Llm;

namespace TaskPilot.Domain.Agents.Pipeline.Edits;

/// <summary>
/// Validates the implementer's structured edits against the files read at the run's base commit and applies them in memory (P6, P7,
/// ADR 0130). Pure: strings in, strings out; it never touches Git, the clone or the file system (ADR 0009). Rules: Modify needs
/// <c>Search</c> exactly once in the current content and a non-null <c>Replace</c> (may be empty); Create needs an absent path and
/// non-empty <c>Content</c>; Delete needs a present path; the path rules of <see cref="EditPaths"/>; reader statuses Excluded,
/// TooLarge, Binary and Invalid are refused; the edited content (<c>Search</c> + <c>Replace</c> + <c>Content</c>, UTF-8 bytes) is
/// at most <c>maxEditBytes</c>. Two edits of one path apply in order on the evolving content.
/// </summary>
public static class EditSet
{
    /// <summary>Applies <paramref name="edits"/> on <paramref name="files"/>; the first violation wins.</summary>
    /// <param name="edits">The edits in application order (model output, untrusted).</param>
    /// <param name="files">The state of every path an edit may touch, read at the base commit. A path without a state is refused
    /// (the handler reads the plan's files to change only).</param>
    /// <param name="maxEditBytes">The cap of <c>PipelineOptions.MaxEditBytes</c>.</param>
    public static EditSetResult Apply(IReadOnlyList<ProposedEdit?> edits, IReadOnlyList<RepositoryFileState> files, int maxEditBytes)
    {
        ArgumentNullException.ThrowIfNull(edits);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxEditBytes, 1);

        var states = new Dictionary<string, RepositoryFileState>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            states.TryAdd(file.Path, file);
        }

        // Path -> (original content, current content, edits); null content = absent.
        var order = new List<string>();
        var current = new Dictionary<string, (string? Original, string? Current, int Edits)>(StringComparer.Ordinal);
        long bytes = 0;

        for (var i = 0; i < edits.Count; i++)
        {
            var number = i + 1;
            var edit = edits[i];
            if (edit is null)
            {
                return Fail(number, null, "the edit is empty");
            }

            var pathRule = EditPaths.Check(edit.Path);
            if (pathRule is not null)
            {
                return Fail(number, edit.Path, pathRule);
            }

            if (!current.TryGetValue(edit.Path, out var entry))
            {
                if (!states.TryGetValue(edit.Path, out var state))
                {
                    return Fail(number, edit.Path, "the path is not one of the plan's files to change");
                }

                var statusRule = StatusRule(state);
                if (statusRule is not null)
                {
                    return Fail(number, edit.Path, statusRule);
                }

                var original = state.Status == FileStatus.Present ? state.Content ?? string.Empty : null;
                entry = (original, original, 0);
                order.Add(edit.Path);
            }

            bytes += Utf8(edit.Search) + Utf8(edit.Replace) + Utf8(edit.Content);
            if (bytes > maxEditBytes)
            {
                return Fail(number, edit.Path, string.Create(
                    CultureInfo.InvariantCulture, $"the total edited content exceeds {maxEditBytes} bytes"));
            }

            var applied = ApplyOne(edit, entry.Current);
            if (applied.Error is not null)
            {
                return Fail(number, edit.Path, applied.Error);
            }

            current[edit.Path] = (entry.Original, applied.Content, entry.Edits + 1);
        }

        var changes = new List<FileChange>();
        foreach (var path in order)
        {
            var (original, final, count) = current[path];
            if (string.Equals(original, final, StringComparison.Ordinal))
            {
                // A no-op (Create then Delete, or a Modify that restores the text) renders nothing.
                continue;
            }

            var kind = original is null ? EditKind.Create : final is null ? EditKind.Delete : EditKind.Modify;
            changes.Add(new FileChange(path, kind, original, final, count));
        }

        // DECISION: an edit set whose net effect is empty is refused (an empty patch is no proposal). Rejected: succeeding with an
        // empty diff, which ChangeProposal refuses anyway.
        return changes.Count == 0 ? EditSetResult.Invalid("edits: the edits change nothing") : EditSetResult.Valid(changes);
    }

    private static string? StatusRule(RepositoryFileState state) => state.Status switch
    {
        FileStatus.Present or FileStatus.Missing => null,
        FileStatus.Excluded => "the path is excluded (secrets, vendored or generated files are never edited)",
        FileStatus.TooLarge => "the file is too large to edit",
        FileStatus.Binary => "the file is binary",
        _ => "the path is invalid",
    };

    private static (string? Content, string? Error) ApplyOne(ProposedEdit edit, string? content)
    {
        switch (edit.Kind)
        {
            case EditKind.Modify:
                if (content is null)
                {
                    return (null, "the file does not exist (use create)");
                }

                if (string.IsNullOrEmpty(edit.Search))
                {
                    return (null, "search is required for modify");
                }

                if (edit.Replace is null)
                {
                    return (null, "replace is required for modify (an empty string deletes the text)");
                }

                return Replace(content, edit.Search, edit.Replace);
            case EditKind.Create:
                if (content is not null)
                {
                    return (null, "the file already exists (use modify)");
                }

                // DECISION: an empty new file is refused: a unified diff cannot carry it portably. Rejected: git-only headers.
                return string.IsNullOrEmpty(edit.Content) ? (null, "content is required for create") : (edit.Content, null);
            case EditKind.Delete:
                return content is null ? (null, "the file does not exist") : (null, null);
            default:
                return (null, "unknown edit kind");
        }
    }

    // DECISION: a search written with LF that is not found literally in a CRLF file is matched once more with CRLF line ends (the
    // replacement converted the same way), so the file keeps its line ends. Rejected: normalising the whole file, which would turn
    // every line into a change.
    private static (string? Content, string? Error) Replace(string content, string search, string replace)
    {
        var count = Occurrences(content, search);
        if (count == 0 && content.Contains("\r\n", StringComparison.Ordinal) && search.Contains('\n', StringComparison.Ordinal)
            && !search.Contains('\r', StringComparison.Ordinal))
        {
            search = search.Replace("\n", "\r\n", StringComparison.Ordinal);
            replace = replace.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", "\r\n", StringComparison.Ordinal);
            count = Occurrences(content, search);
        }

        // DECISION (3.8 review 1, R1-01): untrusted sections reach the model HTML-escaped (the delimiter defence), so a model may copy
        // `&lt;` instead of `<`. A search that is not found literally but whose decoded form is, is applied decoded, replacement
        // included. Rejected: dropping the escaping of the files section (it is the injection defence).
        if (count == 0 && LooksEscaped(search))
        {
            var decoded = Unescape(search);
            if (Occurrences(content, decoded) > 0)
            {
                return Replace(content, decoded, Unescape(replace));
            }
        }

        if (count == 0)
        {
            return (null, "the search text was not found");
        }

        if (count > 1)
        {
            return (null, "the search text appears more than once (add surrounding lines to make it unique)");
        }

        var index = content.IndexOf(search, StringComparison.Ordinal);
        return (string.Concat(content.AsSpan(0, index), replace, content.AsSpan(index + search.Length)), null);
    }

    private static bool LooksEscaped(string text) =>
        text.Contains("&lt;", StringComparison.Ordinal) || text.Contains("&gt;", StringComparison.Ordinal) || text.Contains("&amp;", StringComparison.Ordinal);

    /// <summary>The inverse of <c>PromptBuilder.Escape</c>; <c>&amp;amp;</c> last so <c>&amp;amp;lt;</c> becomes <c>&amp;lt;</c>.</summary>
    internal static string Unescape(string text) =>
        text.Replace("&lt;", "<", StringComparison.Ordinal).Replace("&gt;", ">", StringComparison.Ordinal).Replace("&amp;", "&", StringComparison.Ordinal);

    // Overlapping occurrences count too ("aa" in "aaa" is ambiguous); stops at 2.
    private static int Occurrences(string content, string search)
    {
        var count = 0;
        var index = content.IndexOf(search, StringComparison.Ordinal);
        while (index >= 0 && count < 2)
        {
            count++;
            index = index + 1 < content.Length ? content.IndexOf(search, index + 1, StringComparison.Ordinal) : -1;
        }

        return count;
    }

    private static long Utf8(string? text) => text is null ? 0 : Encoding.UTF8.GetByteCount(text);

    private static EditSetResult Fail(int number, string? path, string rule) =>
        EditSetResult.Invalid(string.Create(CultureInfo.InvariantCulture, $"edit {number} ({EditPaths.Display(path)}): {rule}"));
}
