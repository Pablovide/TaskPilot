using TaskPilot.Domain.Agents.Runtime;

namespace TaskPilot.Domain.Agents.Pipeline.Edits;

/// <summary>The outcome of <see cref="EditSet.Apply"/>: the net changes per file, or the first violation.</summary>
public sealed record EditSetResult
{
    private EditSetResult(IReadOnlyList<FileChange> changes, string? summary, string? error)
    {
        Changes = changes;
        Summary = summary;
        Error = error;
    }

    /// <summary>The changed files in the order of their first edit; empty when invalid.</summary>
    public IReadOnlyList<FileChange> Changes { get; }

    /// <summary>The violation in one line, <c>Edit #&lt;n&gt; (&lt;path&gt;): &lt;rule&gt;</c>; null when valid.</summary>
    public string? Summary { get; }

    /// <summary>
    /// <see cref="Summary"/> plus its hint, sent back to the model for the retry (C14): delimited and escaped like every untrusted
    /// section, because the path and the closest lines are model and repository text. Null when valid.
    /// </summary>
    public string? Error { get; }

    public bool IsValid => Error is null;

    internal static EditSetResult Valid(IReadOnlyList<FileChange> changes) => new(changes, null, null);

    internal static EditSetResult Invalid(string summary, string? hint)
    {
        var text = hint is null ? summary + "." : summary + ".\n" + hint;
        return new([], summary, $"<section name=\"edit-error\">\n{PromptBuilder.Escape(text)}\n</section>");
    }
}
