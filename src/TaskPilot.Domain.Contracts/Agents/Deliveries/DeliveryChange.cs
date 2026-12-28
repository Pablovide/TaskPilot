using TaskPilot.Domain.Agents.Llm;

namespace TaskPilot.Domain.Agents.Deliveries;

/// <summary>
/// The net change of one file of a delivery (C14): what the commit does to it, without the edits that led there.
/// </summary>
/// <param name="Path">The repository-relative path with '/' separators.</param>
/// <param name="Kind">Create (absent before), Delete (absent after) or Modify; never ReplaceFile, which is a Modify here.</param>
/// <param name="OldText">The text at the base commit, exact line endings; null for a Create.</param>
/// <param name="NewText">The text in the agent's commit, exact line endings; null for a Delete.</param>
public sealed record DeliveryChange(string Path, EditKind Kind, string? OldText, string? NewText);
