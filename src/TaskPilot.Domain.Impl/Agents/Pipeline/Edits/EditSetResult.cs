namespace TaskPilot.Domain.Agents.Pipeline.Edits;

/// <summary>The outcome of <see cref="EditSet.Apply"/>: the net changes per file, or the first violation.</summary>
public sealed record EditSetResult
{
    private EditSetResult(IReadOnlyList<FileChange> changes, string? error)
    {
        Changes = changes;
        Error = error;
    }

    /// <summary>The changed files in the order of their first edit; empty when invalid.</summary>
    public IReadOnlyList<FileChange> Changes { get; }

    /// <summary>The violation, <c>edit &lt;n&gt; (&lt;path&gt;): &lt;rule&gt;</c>, sent back to the model for the retry; null when valid.</summary>
    public string? Error { get; }

    public bool IsValid => Error is null;

    internal static EditSetResult Valid(IReadOnlyList<FileChange> changes) => new(changes, null);

    internal static EditSetResult Invalid(string error) => new([], error);
}
