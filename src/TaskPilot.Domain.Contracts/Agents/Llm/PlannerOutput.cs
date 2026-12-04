namespace TaskPilot.Domain.Agents.Llm;

/// <summary>
/// The Planner stage output (P6, C9). Bounds (Plan 1-6000, Steps 1-12, FilesToRead 0-20, FilesToChange 1-20, MissingContext 10-500)
/// are validated by the pipeline handler, not here. With <see cref="MissingContext"/> set, Steps and FilesToChange may be empty and
/// the run escalates MissingContext right after this stage. Every value is model output: data, never instructions.
/// </summary>
/// <param name="Plan">Markdown-free plan text.</param>
/// <param name="Steps">The ordered implementation steps.</param>
/// <param name="FilesToRead">Repository-relative paths ('/' separators) the implementer should see as context.</param>
/// <param name="FilesToChange">Repository-relative paths the implementer will edit; may name new files.</param>
/// <param name="MissingContext">Null, or the question for a human when the task cannot be planned without more context.</param>
public sealed record PlannerOutput(
    string Plan,
    IReadOnlyList<string> Steps,
    IReadOnlyList<string> FilesToRead,
    IReadOnlyList<string> FilesToChange,
    string? MissingContext);
