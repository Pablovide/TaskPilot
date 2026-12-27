using System.Globalization;
using System.Text;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Runtime.Abstractions;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Agents.Pipeline;

/// <summary>
/// Maps the pipeline's inputs (P7) to prompt sections. Every section here holds task, comment, memory, repository or model text and
/// is untrusted: the builder escapes it and wraps it in delimiters, and each template says delimited content is data, never
/// instructions. Shrink order (C17, P7): repository context first, then the conversation (or the changed-content excerpt), then
/// memory; the task, instruction, plan, design, files, diffs and feedback never shrink (a cut file or diff would make the edits wrong).
/// </summary>
public static class PipelinePromptInput
{
    public static PromptTemplateId PlannerTemplate { get; } = PromptTemplateId.Create("planner", 1);

    public static PromptTemplateId ImplementerTemplate { get; } = PromptTemplateId.Create("implementer", 2);

    public static PromptTemplateId ReviewerTemplate { get; } = PromptTemplateId.Create("reviewer", 1);

    // F0: a Minimal run keeps the templates above; the Full profile has its own versions of the implementer and the reviewer.
    public static PromptTemplateId ArchitectTemplate { get; } = PromptTemplateId.Create("architect", 1);

    public static PromptTemplateId FullImplementerTemplate { get; } = PromptTemplateId.Create("implementer", 3);

    public static PromptTemplateId FullReviewerTemplate { get; } = PromptTemplateId.Create("reviewer", 2);

    public static PromptTemplateId TesterTemplate { get; } = PromptTemplateId.Create("tester", 1);

    public const string InstructionSection = "instruction";
    public const string PlanSection = "plan";
    public const string FilesSection = "files";
    public const string ReviewFeedbackSection = "review-feedback";
    public const string TestFeedbackSection = "test-feedback";
    public const string DesignSection = "design";
    public const string PreviousDesignSection = "previous-design";
    public const string PreviousDiffSection = "previous-diff";
    public const string DiffSection = "diff";
    public const string ImplementerNotesSection = "implementer-notes";
    public const string ChangedFilesSection = "changed-files";

    public const int RepositoryShrinkOrder = 1;
    public const int ConversationShrinkOrder = 2;
    public const int MemoryShrinkOrder = 3;

    /// <summary>Repository-context text when there is none (no link, no budget, or the provider failed).</summary>
    public const string NoRepositoryContext = "No repository context available.";

    /// <summary>The section budget of the files and the diff: never cut by the section budget (the helper's guard decides).</summary>
    public const int Unbounded = int.MaxValue;

    public static string TaskText(TaskItem task, string taskKey)
    {
        ArgumentNullException.ThrowIfNull(task);
        var text = new StringBuilder();
        text.Append("Key: ").AppendLine(taskKey);
        text.Append("Title: ").AppendLine(task.Title);
        text.Append("Status: ").AppendLine(task.Status.ToString());
        text.AppendLine("Description:");
        text.Append(string.IsNullOrWhiteSpace(task.Description) ? "(empty)" : task.Description);
        return Lf(text);
    }

    /// <summary>The instruction of the latest hand-over to the agent (P7), or a placeholder.</summary>
    public static string? Instruction(TaskItem task)
    {
        ArgumentNullException.ThrowIfNull(task);
        return task.Reassignments.Where(r => r.To.IsAgent).OrderBy(r => r.At).LastOrDefault()?.Instruction;
    }

    public static string InstructionText(TaskItem task) =>
        Instruction(task) is { } instruction && !string.IsNullOrWhiteSpace(instruction) ? Lf(instruction) : "(no instruction)";

    // As the analyst (3.6): author kind only, never a name.
    public static string ConversationText(TaskItem task)
    {
        ArgumentNullException.ThrowIfNull(task);
        if (task.Comments.Count == 0)
        {
            return "No comments yet.";
        }

        var text = new StringBuilder();
        foreach (var comment in task.Comments.OrderBy(c => c.CreatedAt))
        {
            if (text.Length > 0)
            {
                text.AppendLine();
            }

            text.Append('[').Append(comment.CreatedAt.ToUniversalTime().ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture))
                .Append("] ").Append(comment.Author.IsAgent ? "agent" : "human").Append(": ").Append(comment.Body);
        }

        return Lf(text);
    }

    public static string PlanText(PlannerOutput plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var text = new StringBuilder();
        text.AppendLine("Plan:").AppendLine(plan.Plan.Trim()).AppendLine().AppendLine("Steps:");
        for (var i = 0; i < plan.Steps.Count; i++)
        {
            text.Append(CultureInfo.InvariantCulture, $"{i + 1}. ").AppendLine(plan.Steps[i].Trim());
        }

        text.AppendLine().Append("Files to read: ").AppendLine(plan.FilesToRead.Count == 0 ? "(none)" : string.Join(", ", plan.FilesToRead));
        text.Append("Files to change: ").Append(string.Join(", ", plan.FilesToChange));
        return Lf(text);
    }

    /// <summary>
    /// The full content of every file to change at the base commit, each line numbered <c>n| line</c> (C14), or why it cannot be
    /// edited. A file of at most <paramref name="wholeFileMaxBytes"/> also offers <c>replaceFile</c> (C12).
    /// </summary>
    public static string FilesText(IReadOnlyList<RepositoryFileState> files, int wholeFileMaxBytes)
    {
        ArgumentNullException.ThrowIfNull(files);
        var text = new StringBuilder();
        foreach (var file in files)
        {
            if (text.Length > 0)
            {
                text.Append('\n');
            }

            text.Append("File: ").Append(file.Path).Append('\n');
            switch (file.Status)
            {
                case FileStatus.Present:
                    var content = file.Content ?? string.Empty;
                    text.Append(Encoding.UTF8.GetByteCount(content) <= wholeFileMaxBytes
                            ? "Status: present (modify, replaceFile or delete it)\n"
                            : "Status: present (modify or delete it; too large for replaceFile)\n")
                        .Append("----- begin ").Append(file.Path).Append(" -----\n");
                    AppendNumbered(text, content);
                    text.Append("----- end ").Append(file.Path).Append(" -----\n");
                    break;
                case FileStatus.Missing:
                    text.Append("Status: does not exist (create it)\n");
                    break;
                default:
                    text.Append("Status: ").Append(file.Status.ToString().ToLowerInvariant()).Append(" (cannot be edited)\n");
                    break;
            }
        }

        return text.ToString().TrimEnd('\n');
    }

    private static void AppendNumbered(StringBuilder text, string content)
    {
        var lines = content.Split('\n');
        var count = content.Length == 0 || content.EndsWith('\n') ? lines.Length - 1 : lines.Length;
        for (var i = 0; i < count; i++)
        {
            text.Append(CultureInfo.InvariantCulture, $"{i + 1}| ").Append(lines[i].TrimEnd('\r')).Append('\n');
        }
    }

    public static string FeedbackText(ReviewerOutput review)
    {
        ArgumentNullException.ThrowIfNull(review);
        var text = new StringBuilder();
        text.Append("Reviewer outcome: ").AppendLine(review.Outcome.ToString().ToLowerInvariant());
        text.Append("Rationale: ").AppendLine(review.Rationale.Trim());
        text.Append("Comments:");
        if (review.Comments.Count == 0)
        {
            text.Append(" (none)");
        }

        foreach (var comment in review.Comments)
        {
            text.AppendLine().Append("- ").Append(comment.Path is { } path ? path + ": " : string.Empty).Append(comment.Note.Trim());
        }

        return Lf(text);
    }

    /// <summary>The bounce of the tester (Full), for the implementer that fixes it and the reviewer that checks the fix.</summary>
    public static string TestFeedbackText(TesterOutput validation)
    {
        ArgumentNullException.ThrowIfNull(validation);
        return Lf($"Tester outcome: {validation.Outcome.ToString().ToLowerInvariant()}\n{validation.TestSummary.Trim()}");
    }

    public static string DesignText(ArchitectOutput design)
    {
        ArgumentNullException.ThrowIfNull(design);
        return Lf(design.DesignNotes.Trim());
    }

    public static string NotesText(ImplementerOutput output)
    {
        ArgumentNullException.ThrowIfNull(output);
        return string.IsNullOrWhiteSpace(output.Notes) ? "(no notes)" : Lf(output.Notes.Trim());
    }

    private static string Lf(StringBuilder text) => Lf(text.ToString());

    private static string Lf(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);
}
