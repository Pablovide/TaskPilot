using TaskPilot.Domain.Agents.Llm;

namespace TaskPilot.Domain.Agents.Pipeline.Edits;

/// <summary>
/// The net change of one path after every edit on it was applied in order (P6, P7): what the diff renders.
/// </summary>
/// <param name="Path">The repository-relative path.</param>
/// <param name="Kind">Create (absent before), Delete (absent after) or Modify.</param>
/// <param name="OldContent">The content at the base commit; null for a Create.</param>
/// <param name="NewContent">The content after the edits; null for a Delete.</param>
/// <param name="EditCount">How many edits of the set touched the path.</param>
public sealed record FileChange(string Path, EditKind Kind, string? OldContent, string? NewContent, int EditCount);
