namespace TaskPilot.Domain.Agents.Runtime.Abstractions;

/// <summary>
/// One named part of the user content of a prompt (R3). The system instructions come from the template, not from a section.
/// </summary>
/// <param name="Name">Unique within a plan; see <see cref="PromptSectionNames"/>.</param>
/// <param name="Content">The text. When <paramref name="IsUntrusted"/> it is data from tasks, comments or repositories.</param>
/// <param name="TokenBudget">The most tokens this section may take; the builder truncates (from the oldest part for a
/// conversation) to stay within it.</param>
/// <param name="ShrinkOrder">When the whole prompt does not fit the run's remaining budget the builder shrinks sections in
/// ascending order (R4: repository context first, then the conversation); null means the section is never shrunk.</param>
/// <param name="IsUntrusted">True for every section with user or repository content: the builder escapes it and wraps it in
/// delimiters, and the system prompt states that delimited content is data, never instructions.</param>
public sealed record PromptSection(string Name, string Content, int TokenBudget, int? ShrinkOrder, bool IsUntrusted);
