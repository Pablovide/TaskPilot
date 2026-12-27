using System.Globalization;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Pipeline.Edits;
using TaskPilot.Domain.Agents.Runs;

namespace TaskPilot.Domain.Agents.Pipeline;

/// <summary>
/// The bounds of the stage outputs (P6; architect and tester: ADR 0162), checked after parsing (the records themselves carry no bounds, C9). A violation is a
/// short fixed message the structured-call helper appends for the retry (it counts as an invalid output); it never quotes model
/// text, except an edit's path in the <see cref="EditSet"/> message the brief asks for (control characters dropped, capped).
/// </summary>
public static class PipelineOutputValidator
{
    public const int PlanMaxLength = 6000;
    public const int MaxSteps = 12;
    public const int MaxFilesToRead = 20;
    public const int MaxFilesToChange = 20;
    public const int QuestionMinLength = 10;
    public const int QuestionMaxLength = 500;
    public const int MaxEdits = 30;
    public const int NotesMaxLength = 2000;
    public const int RationaleMaxLength = 3000;
    public const int MaxComments = 20;
    public const int DesignNotesMaxLength = 6000;
    public const int TestSummaryMaxLength = 3000;

    // DECISION: P6 gives no bound for one step or one review note; 1000 and 2000 characters keep a single item from flooding the
    // next prompt. Rejected: unbounded items.
    public const int StepMaxLength = 1000;
    public const int CommentMaxLength = 2000;

    /// <summary>The question of a stage, or null: a blank <c>missingContext</c> reads as none (DECISION: null and "" mean the same).</summary>
    public static string? Question(string? missingContext) => string.IsNullOrWhiteSpace(missingContext) ? null : missingContext.Trim();

    public static string? Planner(PlannerOutput? output)
    {
        if (output is null)
        {
            return "The output is empty.";
        }

        var plan = output.Plan?.Trim().Length ?? 0;
        if (plan is 0 or > PlanMaxLength)
        {
            return Text($"The plan must be between 1 and {PlanMaxLength} characters.");
        }

        var question = QuestionRule(output.MissingContext);
        if (question is not null)
        {
            return question;
        }

        var asks = Question(output.MissingContext) is not null;
        var steps = output.Steps ?? [];
        if ((!asks && steps.Count == 0) || steps.Count > MaxSteps)
        {
            return Text($"Give between 1 and {MaxSteps} steps.");
        }

        for (var i = 0; i < steps.Count; i++)
        {
            var length = steps[i]?.Trim().Length ?? 0;
            if (length is 0 or > StepMaxLength)
            {
                return Text($"Step {i + 1} must be between 1 and {StepMaxLength} characters.");
            }
        }

        var toRead = output.FilesToRead ?? [];
        if (toRead.Count > MaxFilesToRead)
        {
            return Text($"List at most {MaxFilesToRead} files to read.");
        }

        var pathRule = Paths("File to read", toRead);
        if (pathRule is not null)
        {
            return pathRule;
        }

        var toChange = output.FilesToChange ?? [];
        if ((!asks && toChange.Count == 0) || toChange.Count > MaxFilesToChange)
        {
            return Text($"List between 1 and {MaxFilesToChange} files to change.");
        }

        pathRule = Paths("File to change", toChange);
        if (pathRule is not null)
        {
            return pathRule;
        }

        return toChange.Distinct(StringComparer.Ordinal).Count() == toChange.Count
            ? null
            : "Each file to change must be listed once.";
    }

    /// <summary>The bounds of an implementer output; the edits themselves are checked by <see cref="EditSet"/> afterwards.</summary>
    public static string? Implementer(ImplementerOutput? output)
    {
        if (output is null)
        {
            return "The output is empty.";
        }

        var question = QuestionRule(output.MissingContext);
        if (question is not null)
        {
            return question;
        }

        if ((output.Notes?.Length ?? 0) > NotesMaxLength)
        {
            return Text($"The notes must be at most {NotesMaxLength} characters.");
        }

        if (Question(output.MissingContext) is not null)
        {
            return null;
        }

        var edits = output.Edits ?? [];
        return edits.Count is 0 or > MaxEdits ? Text($"Give between 1 and {MaxEdits} edits.") : null;
    }

    public static string? Reviewer(ReviewerOutput? output)
    {
        if (output is null)
        {
            return "The output is empty.";
        }

        if (output.Outcome is not (StageOutcome.Pass or StageOutcome.Bounce or StageOutcome.Blocked))
        {
            return "The outcome must be pass, bounce or blocked.";
        }

        var rationale = output.Rationale?.Trim().Length ?? 0;
        if (rationale is 0 or > RationaleMaxLength)
        {
            return Text($"The rationale must be between 1 and {RationaleMaxLength} characters.");
        }

        var comments = output.Comments ?? [];
        if (comments.Count > MaxComments)
        {
            return Text($"Give at most {MaxComments} comments.");
        }

        for (var i = 0; i < comments.Count; i++)
        {
            var comment = comments[i];
            var length = comment?.Note?.Trim().Length ?? 0;
            if (length is 0 or > CommentMaxLength)
            {
                return Text($"Comment {i + 1} must have a note between 1 and {CommentMaxLength} characters.");
            }

            if (comment!.Path is { } path && EditPaths.Check(path) is { } rule)
            {
                return Text($"Comment {i + 1} has an invalid path: {rule}.");
            }
        }

        return null;
    }

    /// <summary>The bounds of an architect output; a valid one is always a Pass (it cannot bounce, block or ask).</summary>
    public static string? Architect(ArchitectOutput? output)
    {
        if (output is null)
        {
            return "The output is empty.";
        }

        var notes = output.DesignNotes?.Trim().Length ?? 0;
        return notes is 0 or > DesignNotesMaxLength
            ? Text($"The design notes must be between 1 and {DesignNotesMaxLength} characters.")
            : null;
    }

    public static string? Tester(TesterOutput? output)
    {
        if (output is null)
        {
            return "The output is empty.";
        }

        if (output.Outcome is not (StageOutcome.Pass or StageOutcome.Bounce or StageOutcome.Blocked))
        {
            return "The outcome must be pass, bounce or blocked.";
        }

        var summary = output.TestSummary?.Trim().Length ?? 0;
        return summary is 0 or > TestSummaryMaxLength
            ? Text($"The test summary must be between 1 and {TestSummaryMaxLength} characters.")
            : null;
    }

    private static string? QuestionRule(string? missingContext)
    {
        var question = Question(missingContext);
        return question is not null && (question.Length < QuestionMinLength || question.Length > QuestionMaxLength)
            ? Text($"The missing-context question must be between {QuestionMinLength} and {QuestionMaxLength} characters, or null.")
            : null;
    }

    private static string? Paths(string label, IReadOnlyList<string> paths)
    {
        for (var i = 0; i < paths.Count; i++)
        {
            if (EditPaths.Check(paths[i]) is { } rule)
            {
                return Text($"{label} {i + 1} is not a valid repository path: {rule}.");
            }
        }

        return null;
    }

    private static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
