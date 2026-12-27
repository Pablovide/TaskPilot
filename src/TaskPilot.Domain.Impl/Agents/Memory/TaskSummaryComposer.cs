using System.Globalization;
using System.Text;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Agents.Memory;

/// <summary>
/// Composes the per-run summary of a finished pipeline run (P4, C15, ADR 0128): deterministic, no model call, plain text with
/// fixed labels, at most <see cref="TaskSummary.BodyMaxLength"/> characters. The first line is the <see cref="ComposedSummary.Headline"/>
/// (the memory provider shows older summaries by their first line, and the missing-context hand-back starts its note with it).
/// </summary>
/// <remarks>
/// Model output (plan, rationale, question) enters the body only as flattened, truncated text: it stays data for the humans and
/// for the next prompt, where the memory section is delimited and escaped. The escalation and failure reasons are the run's fixed
/// texts (C4), never model output.
/// </remarks>
public static class TaskSummaryComposer
{
    /// <summary>Characters of the instruction kept in the body (P4).</summary>
    public const int InstructionMaxLength = 300;

    /// <summary>Characters of the plan headline (its first lines).</summary>
    public const int PlanMaxLength = 400;

    /// <summary>Lines of the plan the headline takes.</summary>
    public const int PlanLines = 3;

    /// <summary>Characters of the reviewer rationale kept in the body; in Full also of the design notes and of the tester's summary.</summary>
    public const int RationaleMaxLength = 600;

    /// <summary>Characters of the missing-context question kept in the body.</summary>
    public const int QuestionMaxLength = 500;

    /// <summary>Files listed before "and n more".</summary>
    public const int MaxFilesListed = 20;

    private const string Ellipsis = "...";

    /// <summary>Summary outcome of a terminal run (C15): Succeeded -> Completed; Escalated or Cancelled with at least one stage ->
    /// Partial; Failed, or Escalated / Cancelled with no stage -> Failed.</summary>
    public static SummaryOutcome OutcomeOf(AgentRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return run.Status switch
        {
            AgentRunStatus.Succeeded => SummaryOutcome.Completed,
            AgentRunStatus.Escalated or AgentRunStatus.Cancelled when run.Stages.Count > 0 => SummaryOutcome.Partial,
            _ => SummaryOutcome.Failed,
        };
    }

    /// <summary>The one-line headline of a terminal run (also the first line of <see cref="Compose"/>'s body).</summary>
    public static string HeadlineOf(AgentRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        var stages = Count(run.Stages.Count, "stage");
        return run.Status switch
        {
            AgentRunStatus.Succeeded => string.Create(
                CultureInfo.InvariantCulture,
                $"Pipeline run completed: proposal changes {Count(Files(run).Count, "file")}, review passed after {Count(run.ReviewCycles, "review loop")}."),
            AgentRunStatus.Escalated => $"Pipeline run escalated ({run.EscalationKind?.ToString() ?? "unknown"}) after {stages}.",
            AgentRunStatus.Cancelled => $"Pipeline run cancelled after {stages}.",
            AgentRunStatus.Failed => $"Pipeline run failed after {stages}: {Plain(run.FailureReason ?? AgentRunReasons.Unexpected, 200)}",
            _ => $"Pipeline run {run.Status.ToString().ToLowerInvariant()} after {stages}.",
        };
    }

    /// <summary>
    /// The body of the summary of <paramref name="run"/> (terminal, Kind Pipeline) on <paramref name="task"/>;
    /// <paramref name="handover"/> is the hand-over that queued it (instruction, branch), null when it cannot be found.
    /// </summary>
    public static ComposedSummary Compose(AgentRun run, TaskItem task, Reassignment? handover)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(task);

        var headline = HeadlineOf(run);
        var outcome = OutcomeOf(run);
        var body = new StringBuilder();
        Line(body, headline);
        Line(body, "Outcome: " + outcome);
        Line(body, "Run status: " + run.Status);
        if (run.Limits.Profile == PipelineProfile.Full)
        {
            // The cut below takes the end, so the reason and the facts stand before the long texts, and the file list is last.
            AppendEnding(body, run);
            Line(body, ReviewLoops(run));
            Line(body, string.Create(CultureInfo.InvariantCulture, $"Test loops: {run.TestCycles} of {run.Limits.MaxTestCycles}"));
            AppendFacts(body, run, task, handover);
            Line(body, "Instruction: " + Plain(handover?.Instruction, InstructionMaxLength));
            Line(body, "Plan: " + PlanHeadline(run));
            Line(body, "Design: " + Plain(
                StageOutputReader.Text(StageOutputReader.Last(run, PipelineStage.Architect)?.Output, "designNotes"), RationaleMaxLength));
            Line(body, "Review: " + ReviewText(run));
            Line(body, "Validation: " + ValidationText(run));
            Line(body, "Files: " + FilesText(run));
        }
        else
        {
            Line(body, "Instruction: " + Plain(handover?.Instruction, InstructionMaxLength));
            Line(body, "Plan: " + PlanHeadline(run));
            Line(body, "Files: " + FilesText(run));
            Line(body, "Review: " + ReviewText(run));
            Line(body, ReviewLoops(run));
            AppendEnding(body, run);
            AppendFacts(body, run, task, handover);
        }

        var text = body.ToString().TrimEnd('\n');
        if (text.Length > TaskSummary.BodyMaxLength)
        {
            text = text[..(TaskSummary.BodyMaxLength - Ellipsis.Length)] + Ellipsis;
        }

        return new ComposedSummary(text, headline, outcome);
    }

    /// <summary>
    /// Flattens text to one markdown-free line: line breaks and tabs become spaces, control characters, backticks and asterisks
    /// are removed, runs of spaces collapse; longer than <paramref name="maxLength"/> ends with an ellipsis. Null or blank: "none".
    /// </summary>
    public static string Plain(string? text, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "none";
        }

        var flat = new StringBuilder(text.Length);
        var space = false;
        foreach (var c in text)
        {
            if (char.IsWhiteSpace(c))
            {
                space = flat.Length > 0;
                continue;
            }

            if (char.IsControl(c) || c is '`' or '*')
            {
                continue;
            }

            if (space)
            {
                flat.Append(' ');
                space = false;
            }

            flat.Append(c);
        }

        var result = flat.ToString();
        if (result.Length == 0)
        {
            return "none";
        }

        return result.Length <= maxLength ? result : result[..(maxLength - Ellipsis.Length)].TrimEnd() + Ellipsis;
    }

    // Why the run ended: escalation, missing-context question, failure.
    private static void AppendEnding(StringBuilder body, AgentRun run)
    {
        if (run.Status == AgentRunStatus.Escalated)
        {
            Line(body, $"Escalation: {run.EscalationKind?.ToString() ?? "unknown"}. {Plain(run.FailureReason, 200)}");
        }

        if (StageOutputReader.MissingContextQuestion(run) is { } question)
        {
            Line(body, "Missing context: " + Plain(question, QuestionMaxLength));
        }

        if (run.Status == AgentRunStatus.Failed)
        {
            Line(body, "Failure: " + Plain(run.FailureReason ?? AgentRunReasons.Unexpected, 200));
        }
    }

    private static void AppendFacts(StringBuilder body, AgentRun run, TaskItem task, Reassignment? handover)
    {
        Line(body, string.Create(
            CultureInfo.InvariantCulture,
            $"Tokens: {run.TokenUsage.Total} (input {run.TokenUsage.Input}, output {run.TokenUsage.Output}) of {run.TokenBudget}"));
        Line(body, "Model: " + Plain(run.Model, 200));
        Line(body, "Base commit: " + (run.BaseCommit ?? run.Proposal?.BaseCommit ?? "none"));
        Line(body, "Branch: " + (run.Branch?.Value ?? run.Proposal?.Branch.Value ?? handover?.Branch.Value ?? task.WorkingBranch?.Value ?? "none"));
    }

    private static string ReviewLoops(AgentRun run) =>
        string.Create(CultureInfo.InvariantCulture, $"Review loops: {run.ReviewCycles} of {run.Limits.MaxReviewCycles}");

    private static void Line(StringBuilder body, string text) => body.Append(text).Append('\n');

    private static string Count(int value, string noun) =>
        string.Create(CultureInfo.InvariantCulture, $"{value} {noun}{(value == 1 ? string.Empty : "s")}");

    private static string PlanHeadline(AgentRun run)
    {
        var plan = StageOutputReader.Text(StageOutputReader.Last(run, PipelineStage.Planner)?.Output, "plan") ?? run.Proposal?.Plan;
        if (plan is null)
        {
            return "none";
        }

        var lines = plan.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).Take(PlanLines);
        return Plain(string.Join(' ', lines), PlanMaxLength);
    }

    // The proposal's edits when the run succeeded; otherwise the last implementer attempt's edits, marked as not proposed.
    private static IReadOnlyList<(string Path, Llm.EditKind Kind, int Count)> Files(AgentRun run) =>
        run.Proposal is { } proposal
            ? StageOutputReader.Edits(proposal.EditsJson)
            : StageOutputReader.Edits(StageOutputReader.Last(run, PipelineStage.Implementer)?.Output);

    private static string FilesText(AgentRun run)
    {
        var files = Files(run);
        if (files.Count == 0)
        {
            return "none";
        }

        var listed = string.Join("; ", files.Take(MaxFilesListed).Select(f => $"{Plain(f.Path, 200)} ({f.Kind}, {Count(f.Count, "edit")})"));
        var more = files.Count > MaxFilesListed ? $"; and {files.Count - MaxFilesListed} more" : string.Empty;
        var suffix = run.Proposal is null ? " (last implementer attempt, not proposed)" : string.Empty;
        return listed + more + suffix;
    }

    private static string ReviewText(AgentRun run)
    {
        var review = StageOutputReader.Last(run, PipelineStage.Reviewer);
        if (review is null)
        {
            return "none";
        }

        return $"{review.Outcome}. {Plain(StageOutputReader.Text(review.Output, "rationale"), RationaleMaxLength)}";
    }

    // ADR 0162: the fixed line stands before the tester's text; the model's words cannot turn it into a test run.
    private static string ValidationText(AgentRun run) => StageOutputReader.Last(run, PipelineStage.Tester) is { } validation
        ? $"{ChangeProposal.StaticValidationOnly} {validation.Outcome}. {Plain(StageOutputReader.Text(validation.Output, "testSummary"), RationaleMaxLength)}"
        : "none";
}
