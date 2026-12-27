using System.Globalization;
using System.Text;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Runs;

namespace TaskPilot.Domain.Agents.Pipeline.Edits;

/// <summary>
/// Validates the implementer's structured edits against the files read at the run's base commit and applies them in memory (P6, P7,
/// ADR 0130, 0140). Pure: strings in, strings out; it never touches Git, the clone or the file system. Rules: Modify needs
/// <c>Search</c> to match one place of the current content (tolerant, ADR 0140) and a non-null <c>Replace</c> (may be
/// empty); ReplaceFile needs a present file of at most <c>wholeFileMaxBytes</c> and non-empty <c>Content</c>; Create needs an absent path and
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
    /// <param name="wholeFileMaxBytes">The cap of <c>PipelineOptions.WholeFileMaxBytes</c>.</param>
    /// <param name="willBePushed">True when the change will be pushed (G6): the paths of <see cref="CiPaths"/> are refused, and so is a
    /// path that is a file and a folder in the same change, which the commit cannot carry.</param>
    public static EditSetResult Apply(
        IReadOnlyList<ProposedEdit?> edits,
        IReadOnlyList<RepositoryFileState> files,
        int maxEditBytes,
        int wholeFileMaxBytes = PipelineOptions.DefaultWholeFileMaxBytes,
        bool willBePushed = false)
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

            if (willBePushed && CiPaths.IsCiFile(edit.Path))
            {
                return Fail(number, edit.Path, "CI files cannot be edited, because the change is pushed to the repository; leave this file as it is");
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

            var applied = ApplyOne(edit, entry.Current, entry.Original, wholeFileMaxBytes);
            if (applied.Error is not null)
            {
                return Fail(number, edit.Path, applied.Error.Rule, applied.Error.Hint);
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

        if (willBePushed && FileAndFolder(changes) is var (parent, below))
        {
            var last = edits.Count;
            while (edits[last - 1]!.Path != below.Path && edits[last - 1]!.Path != parent.Path)
            {
                last--;
            }

            return Fail(last, edits[last - 1]!.Path, $"{EditPaths.Display(parent.Path)} is a file and also the folder of "
                + $"{EditPaths.Display(below.Path)} in this change, which cannot be pushed; leave the existing one and give the new one another name");
        }

        // DECISION: an edit set whose net effect is empty is refused (an empty patch is no proposal). Rejected: succeeding with an
        // empty diff, which ChangeProposal refuses anyway.
        return changes.Count == 0 ? EditSetResult.Invalid("edits: the edits change nothing", null) : EditSetResult.Valid(changes);
    }

    /// <summary>The first change whose path is also a parent of another change (a file replaced by a folder, or the reverse).</summary>
    // DECISION (ADR 0168): only paths of the change itself are compared. The reader answers Missing for a folder and for a path below
    // a file, so a clash with a file nobody edits is still found only by the writer.
    private static (FileChange File, FileChange Below)? FileAndFolder(List<FileChange> changes)
    {
        foreach (var file in changes)
        {
            if (changes.Find(other => other.Path.StartsWith(file.Path + "/", StringComparison.Ordinal)) is { } below)
            {
                return (file, below);
            }
        }

        return null;
    }

    private static string? StatusRule(RepositoryFileState state) => state.Status switch
    {
        FileStatus.Present or FileStatus.Missing => null,
        FileStatus.Excluded => "the path is excluded (secrets, vendored or generated files are never edited)",
        FileStatus.TooLarge => "the file is too large to edit",
        FileStatus.Binary => "the file is binary",
        _ => "the path is invalid",
    };

    private static (string? Content, Violation? Error) ApplyOne(
        ProposedEdit edit, string? content, string? original, int wholeFileMaxBytes)
    {
        switch (edit.Kind)
        {
            case EditKind.Modify:
                if (content is null)
                {
                    return (null, new Violation("the file does not exist (use create)"));
                }

                if (string.IsNullOrEmpty(edit.Search))
                {
                    return (null, new Violation("search is required for modify"));
                }

                if (edit.Replace is null)
                {
                    return (null, new Violation("replace is required for modify (an empty string deletes the text)"));
                }

                return Modify(content, edit.Search, edit.Replace);
            case EditKind.Create:
                if (content is not null)
                {
                    return (null, new Violation("the file already exists (use modify)"));
                }

                // DECISION: an empty new file is refused: a unified diff cannot carry it portably. Rejected: git-only headers.
                return string.IsNullOrEmpty(edit.Content) ? (null, new Violation("content is required for create")) : (edit.Content, null);
            case EditKind.Delete:
                return content is null ? (null, new Violation("the file does not exist")) : (null, null);
            case EditKind.ReplaceFile:
                return ReplaceWholeFile(edit, content, original, wholeFileMaxBytes);
            default:
                return (null, new Violation("unknown edit kind"));
        }
    }

    // C12: the whole new content of a small existing file. DECISION: what a small model gets wrong around the content is repaired
    // (copied line numbers starting at 1, escaped markup of an unescaped file, line ends, the final line end). Rejected: taking
    // the text as sent, which would put the numbers or `&lt;` into the file.
    private static (string? Content, Violation? Error) ReplaceWholeFile(
        ProposedEdit edit, string? content, string? original, int wholeFileMaxBytes)
    {
        if (content is null || original is null)
        {
            return (null, new Violation("the file does not exist (use create)"));
        }

        if (Utf8(original) > wholeFileMaxBytes)
        {
            return (null, new Violation("WholeFileTooLarge", string.Create(
                CultureInfo.InvariantCulture, $"The file is larger than {wholeFileMaxBytes} bytes: use modify.")));
        }

        if (string.IsNullOrEmpty(edit.Content))
        {
            return (null, new Violation("content is required for replaceFile"));
        }

        var text = edit.Content;
        if (text.StartsWith("1| ", StringComparison.Ordinal) && SearchMatcher.AllNumbered(text)
            && !SearchMatcher.HasNumberedLines(original))
        {
            text = SearchMatcher.StripNumbers(text);
        }

        if (!text.Contains('<', StringComparison.Ordinal) && original.Contains('<', StringComparison.Ordinal)
            && text.Contains("&lt;", StringComparison.Ordinal) && !original.Contains("&lt;", StringComparison.Ordinal))
        {
            text = Unescape(text);
        }

        var eol = original.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        text = SearchMatcher.WithLineEnds(text, eol);
        return (original.EndsWith('\n') && !text.EndsWith('\n') ? text + eol : text, null);
    }

    private static (string? Content, Violation? Error) Modify(string content, string search, string replace)
    {
        var match = SearchMatcher.Replace(content, search, replace);
        return match.Status switch
        {
            SearchMatcher.Status.Applied => (match.Content, null),
            SearchMatcher.Status.Ambiguous => (null, new Violation(
                "SearchAmbiguous", "The search text appears more than once: add surrounding lines to make it unique.")),
            _ => (null, new Violation(
                "SearchNotFound",
                "The search text was not found. Copy it from the file, without the line numbers.\nClosest lines:"
                    + SearchMatcher.ClosestLines(content, search))),
        };
    }

    /// <summary>The inverse of <c>PromptBuilder.Escape</c>; <c>&amp;amp;</c> last so <c>&amp;amp;lt;</c> becomes <c>&amp;lt;</c>.</summary>
    internal static string Unescape(string text) =>
        text.Replace("&lt;", "<", StringComparison.Ordinal).Replace("&gt;", ">", StringComparison.Ordinal).Replace("&amp;", "&", StringComparison.Ordinal);

    private static long Utf8(string? text) => text is null ? 0 : Encoding.UTF8.GetByteCount(text);

    private static EditSetResult Fail(int number, string? path, string rule, string? hint = null) => EditSetResult.Invalid(
        string.Create(CultureInfo.InvariantCulture, $"Edit #{number} ({EditPaths.Display(path)}): {rule}"), hint);

    private sealed record Violation(string Rule, string? Hint = null);
}
