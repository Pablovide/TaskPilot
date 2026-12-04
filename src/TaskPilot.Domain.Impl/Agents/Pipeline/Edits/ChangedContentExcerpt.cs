using System.Globalization;
using System.Text;
using TaskPilot.Domain.Agents.Llm;

namespace TaskPilot.Domain.Agents.Pipeline.Edits;

/// <summary>
/// The reviewer's view of the changed files' NEW content around the edits (P7): for each created or modified file, the new lines
/// within <see cref="WindowLines"/> of a changed line, numbered, with <c>...</c> between windows; deleted files are named only.
/// </summary>
public static class ChangedContentExcerpt
{
    // DECISION: 20 lines around each change give the reviewer the surrounding code without the whole file (the diff already has
    // 3 lines of context). Rejected: the full new files, which would crowd the reviewer's budget on large files.
    public const int WindowLines = 20;

    public static string Render(IReadOnlyList<FileChange> changes)
    {
        ArgumentNullException.ThrowIfNull(changes);
        var text = new StringBuilder();
        foreach (var change in changes)
        {
            if (text.Length > 0)
            {
                text.Append('\n');
            }

            text.Append("File: ").Append(change.Path).Append(" (").Append(KindText(change.Kind)).Append(")\n");
            if (change.Kind == EditKind.Delete)
            {
                continue;
            }

            var newLines = LineDiff.SplitLines(change.NewContent);
            var changed = LineDiff.Compute(LineDiff.SplitLines(change.OldContent), newLines)
                .Where(o => o.Kind == DiffOpKind.Insert)
                .Select(o => o.NewIndex)
                .ToList();
            if (changed.Count == 0)
            {
                // Only removals: show the lines around where they were.
                changed = LineDiff.Compute(LineDiff.SplitLines(change.OldContent), newLines)
                    .Where(o => o.Kind == DiffOpKind.Delete)
                    .Select(o => Math.Min(o.NewIndex, Math.Max(0, newLines.Count - 1)))
                    .ToList();
            }

            var shown = new bool[newLines.Count];
            foreach (var index in changed)
            {
                for (var i = Math.Max(0, index - WindowLines); i <= Math.Min(newLines.Count - 1, index + WindowLines); i++)
                {
                    shown[i] = true;
                }
            }

            var gap = false;
            for (var i = 0; i < newLines.Count; i++)
            {
                if (!shown[i])
                {
                    gap = true;
                    continue;
                }

                if (gap)
                {
                    text.Append("...\n");
                    gap = false;
                }

                text.Append(string.Create(CultureInfo.InvariantCulture, $"{i + 1,5}| "))
                    .Append(newLines[i].TrimEnd('\n').TrimEnd('\r')).Append('\n');
            }

            if (gap)
            {
                text.Append("...\n");
            }
        }

        return text.ToString().TrimEnd('\n');
    }

    private static string KindText(EditKind kind) => kind switch
    {
        EditKind.Create => "created",
        EditKind.Delete => "deleted",
        _ => "modified",
    };
}
