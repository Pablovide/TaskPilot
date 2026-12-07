using System.Globalization;
using System.Text;
using TaskPilot.Domain.Agents.Llm;

namespace TaskPilot.Domain.Agents.Pipeline.Edits;

/// <summary>
/// Renders <see cref="FileChange"/>s as one unified diff in Git's format (P7, ADR 0130): a <c>diff --git a/p b/p</c> header,
/// <c>new file mode 100644</c> / <c>deleted file mode 100644</c> for created / deleted files, <c>--- a/p</c> or <c>--- /dev/null</c>,
/// <c>+++ b/p</c> or <c>+++ /dev/null</c>, hunks with <see cref="ContextLines"/> lines of context and
/// <c>\ No newline at end of file</c> after a last line without a terminator. Line ends are kept as they are (CRLF stays CRLF), so
/// the text is <c>git apply</c> compatible; it is what the reviewer, the human and the patch download see.
/// </summary>
public static class UnifiedDiffRenderer
{
    public const int ContextLines = 3;

    public const string NoNewlineMarker = "\\ No newline at end of file";

    /// <summary>The diff of every change, in order; an empty list renders an empty string.</summary>
    public static string Render(IReadOnlyList<FileChange> changes)
    {
        ArgumentNullException.ThrowIfNull(changes);
        var text = new StringBuilder();
        foreach (var change in changes)
        {
            RenderFile(text, change);
        }

        return text.ToString();
    }

    /// <summary>Added and removed line counts of one change (for summaries; not part of the diff).</summary>
    public static (int Added, int Removed) Count(FileChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        var ops = LineDiff.Compute(LineDiff.SplitLines(change.OldContent), LineDiff.SplitLines(change.NewContent));
        return (ops.Count(o => o.Kind == DiffOpKind.Insert), ops.Count(o => o.Kind == DiffOpKind.Delete));
    }

    private static void RenderFile(StringBuilder text, FileChange change)
    {
        var path = change.Path;
        text.Append("diff --git a/").Append(path).Append(" b/").Append(path).Append('\n');
        if (change.Kind == EditKind.Create)
        {
            text.Append("new file mode 100644\n");
        }
        else if (change.Kind == EditKind.Delete)
        {
            text.Append("deleted file mode 100644\n");
        }

        var oldLines = LineDiff.SplitLines(change.OldContent);
        var newLines = LineDiff.SplitLines(change.NewContent);
        var ops = LineDiff.Compute(oldLines, newLines);
        var hunks = Hunks(ops);
        if (hunks.Count == 0)
        {
            // Only an empty file deleted: Git's header alone carries it.
            return;
        }

        text.Append(change.Kind == EditKind.Create ? "--- /dev/null" : "--- a/" + path).Append('\n');
        text.Append(change.Kind == EditKind.Delete ? "+++ /dev/null" : "+++ b/" + path).Append('\n');
        foreach (var (start, end) in hunks)
        {
            RenderHunk(text, ops, start, end, oldLines, newLines);
        }
    }

    // Groups the changes: two changes separated by at most 2 * ContextLines equal lines share a hunk.
    private static List<(int Start, int End)> Hunks(List<DiffOp> ops)
    {
        var hunks = new List<(int Start, int End)>();
        var first = -1;
        var last = -1;
        for (var i = 0; i < ops.Count; i++)
        {
            if (ops[i].Kind == DiffOpKind.Equal)
            {
                continue;
            }

            if (first < 0)
            {
                first = i;
            }
            else if (i - last - 1 > 2 * ContextLines)
            {
                hunks.Add((Math.Max(0, first - ContextLines), Math.Min(ops.Count - 1, last + ContextLines)));
                first = i;
            }

            last = i;
        }

        if (first >= 0)
        {
            hunks.Add((Math.Max(0, first - ContextLines), Math.Min(ops.Count - 1, last + ContextLines)));
        }

        return hunks;
    }

    private static void RenderHunk(
        StringBuilder text, List<DiffOp> ops, int start, int end, List<string> oldLines, List<string> newLines)
    {
        var oldCount = 0;
        var newCount = 0;
        for (var i = start; i <= end; i++)
        {
            oldCount += ops[i].Kind != DiffOpKind.Insert ? 1 : 0;
            newCount += ops[i].Kind != DiffOpKind.Delete ? 1 : 0;
        }

        // An empty range names the line before it (0 at the top of the file), as Git does.
        var oldStart = oldCount == 0 ? ops[start].OldIndex : ops[start].OldIndex + 1;
        var newStart = newCount == 0 ? ops[start].NewIndex : ops[start].NewIndex + 1;
        text.Append("@@ -").Append(Range(oldStart, oldCount)).Append(" +").Append(Range(newStart, newCount)).Append(" @@\n");

        for (var i = start; i <= end; i++)
        {
            var op = ops[i];
            var (prefix, line) = op.Kind switch
            {
                DiffOpKind.Equal => (' ', oldLines[op.OldIndex]),
                DiffOpKind.Delete => ('-', oldLines[op.OldIndex]),
                _ => ('+', newLines[op.NewIndex]),
            };
            text.Append(prefix).Append(line);
            if (!line.EndsWith('\n'))
            {
                text.Append('\n').Append(NoNewlineMarker).Append('\n');
            }
        }
    }

    private static string Range(int start, int count) => count == 1
        ? start.ToString(CultureInfo.InvariantCulture)
        : string.Create(CultureInfo.InvariantCulture, $"{start},{count}");
}
