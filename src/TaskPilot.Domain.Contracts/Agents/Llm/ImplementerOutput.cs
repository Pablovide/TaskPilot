namespace TaskPilot.Domain.Agents.Llm;

/// <summary>
/// The Implementer stage output (P6, C9): structured edits instead of a free patch, so they can be validated against the clone and
/// rendered as a unified diff by TaskPilot. Bounds (Edits 1-30, Notes 0-2000) are validated by the pipeline handler; with
/// <see cref="MissingContext"/> set, Edits may be empty.
/// </summary>
/// <param name="Edits">The edits, in application order.</param>
/// <param name="Notes">Short notes for the reviewer (may be empty).</param>
/// <param name="MissingContext">Null, or the question for a human when the plan cannot be implemented without more context.</param>
public sealed record ImplementerOutput(IReadOnlyList<ProposedEdit> Edits, string Notes, string? MissingContext);
