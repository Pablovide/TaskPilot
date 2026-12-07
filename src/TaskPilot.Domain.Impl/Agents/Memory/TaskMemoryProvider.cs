using System.Globalization;
using System.Text;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Runtime;
using TaskPilot.Domain.Agents.Runtime.Abstractions;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Agents.Memory;

/// <summary>
/// The task memory section (P4, C17, ADR 0128). Content, newest first: the latest hand-over to the agent (instruction, context
/// note, branch, who, when) in full; the newest <see cref="FullSummaries"/> summaries in full; older summaries as one-line
/// headlines (their first line); earlier reassignments as one-liners. Over the budget, the oldest summary or reassignment block is
/// dropped first; the hand-over is never dropped and is truncated only when it alone exceeds the budget.
/// </summary>
/// <remarks>
/// DECISION: people appear by kind ("a human", "the agent"), never by name or id, like the analyst's conversation section: the
/// model needs who is a human, not who exactly, and names are personal data that need not reach a provider.
/// DECISION: the text is raw; escaping and delimiting are the builder's job (<see cref="PromptSection.IsUntrusted"/>), but the
/// budget is measured on the escaped text so the builder does not cut it again.
/// </remarks>
public sealed class TaskMemoryProvider(ITokenEstimator tokens, double memoryShare) : ITaskMemoryProvider
{
    /// <summary>Summaries shown in full; older ones are one-line headlines (P4).</summary>
    public const int FullSummaries = 3;

    /// <summary>Shrink order of the memory section: after the repository context (1) and the conversation (2) (C17, P7).</summary>
    public const int MemoryShrinkOrder = 3;

    /// <summary>Characters of a one-liner (older headline, earlier reassignment note).</summary>
    public const int OneLinerMaxLength = 200;

    public PromptSection? Build(TaskItem task, int tokenBudget)
    {
        ArgumentNullException.ThrowIfNull(task);
        if (task.Reassignments.Count == 0 && task.Summaries.Count == 0)
        {
            return null;
        }

        var budget = Math.Max(0, tokenBudget);
        if (budget == 0)
        {
            return new PromptSection(PromptSectionNames.Memory, string.Empty, 0, MemoryShrinkOrder, IsUntrusted: true);
        }

        // R1-02: a fresh load does not keep insertion order; work on the reassignments in time order (stable for equal times).
        var history = task.Reassignments.OrderBy(r => r.At).ToList();
        var handover = history.Select((r, i) => (r, i)).Where(x => x.r.To.IsAgent).Select(x => (int?)x.i).LastOrDefault();
        var blocks = new List<Block>();
        if (handover is { } handoverIndex)
        {
            blocks.Add(new Block(history[handoverIndex].At, HandoverText(history[handoverIndex]), Fixed: true));
        }

        var summaries = task.Summaries.Select((s, i) => (s, i)).OrderByDescending(x => x.s.At).ThenByDescending(x => x.i).Select(x => x.s).ToList();
        for (var i = 0; i < summaries.Count; i++)
        {
            blocks.Add(new Block(summaries[i].At, i < FullSummaries ? SummaryText(summaries[i]) : SummaryHeadline(summaries[i]), Fixed: false));
        }

        var reassignments = history.Select((r, i) => (r, i))
            .Where(x => x.i != handover)
            .OrderByDescending(x => x.r.At).ThenByDescending(x => x.i)
            .Select(x => x.r);
        blocks.AddRange(reassignments.Select(r => new Block(r.At, ReassignmentLine(r), Fixed: false)));

        // Drop the oldest droppable block until the section fits (stable: equal times drop the later-listed, i.e. older, block).
        while (Estimate(Join(blocks)) > budget)
        {
            var droppable = blocks.Select((b, i) => (b, i)).Where(x => !x.b.Fixed).ToList();
            if (droppable.Count == 0)
            {
                break;
            }

            var oldest = droppable.OrderBy(x => x.b.At).ThenByDescending(x => x.i).First();
            blocks.RemoveAt(oldest.i);
        }

        var content = Join(blocks);
        if (Estimate(content) > budget)
        {
            content = Truncate(content, budget);
        }

        return new PromptSection(PromptSectionNames.Memory, content, budget, MemoryShrinkOrder, IsUntrusted: true);
    }

    public int BudgetFor(int callBudget) => callBudget <= 0 ? 0 : (int)Math.Floor(callBudget * memoryShare);

    private static string HandoverText(Reassignment handover)
    {
        var text = new StringBuilder();
        text.Append("Latest hand-over to the agent (").Append(Timestamp(handover.At)).Append(", by ").Append(Who(handover.By)).Append("):\n");
        text.Append("Instruction: ").Append(handover.Instruction ?? "none").Append('\n');
        if (!string.IsNullOrWhiteSpace(handover.ContextNote))
        {
            text.Append("Context note: ").Append(handover.ContextNote).Append('\n');
        }
        text.Append("Branch: ").Append(handover.Branch.Value);
        return Lf(text.ToString());
    }

    private static string SummaryText(TaskSummary summary) =>
        Lf($"Summary ({Timestamp(summary.At)}, {Who(summary.Author)}, {summary.Outcome}):\n{summary.Body}");

    private static string SummaryHeadline(TaskSummary summary) =>
        $"Older summary ({Timestamp(summary.At)}, {Who(summary.Author)}, {summary.Outcome}): {OneLine(FirstLine(summary.Body))}";

    private static string ReassignmentLine(Reassignment reassignment) =>
        $"Earlier reassignment ({Timestamp(reassignment.At)}, {Who(reassignment.From)} -> {Who(reassignment.To)}): {OneLine(reassignment.ContextNote ?? string.Empty)}";

    private static string Who(Actor actor) => actor.IsAgent ? "the agent" : "a human";

    private static string FirstLine(string text)
    {
        var normalized = Lf(text).TrimStart('\n');
        var end = normalized.IndexOf('\n', StringComparison.Ordinal);
        return end < 0 ? normalized : normalized[..end];
    }

    private static string OneLine(string text) => TaskSummaryComposer.Plain(text, OneLinerMaxLength);

    private static string Timestamp(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture);

    private static string Lf(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    private static string Join(List<Block> blocks) => string.Join("\n\n", blocks.Select(b => b.Text));

    private int Estimate(string text) => tokens.Estimate(PromptBuilder.Escape(text));

    // The hand-over alone does not fit: keep its beginning, cut at a line end when possible, and mark the cut.
    private string Truncate(string content, int budget)
    {
        int low = 0, high = content.Length - 1, best = -1;
        while (low <= high)
        {
            var middle = low + ((high - low) / 2);
            if (Estimate(content[..middle] + "\n" + PromptBuilder.TruncatedMarker) <= budget)
            {
                best = middle;
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        if (best <= 0)
        {
            return string.Empty;
        }

        var newline = content.LastIndexOf('\n', best - 1);
        var cut = newline > 0 ? newline : best;
        return content[..cut] + "\n" + PromptBuilder.TruncatedMarker;
    }

    private sealed record Block(DateTimeOffset At, string Text, bool Fixed);
}
