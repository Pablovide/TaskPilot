namespace TaskPilot.Domain.Agents.Llm;

/// <summary>
/// One structured edit of the Implementer (P6, C9). The rules (Modify: Search present exactly once and Replace not null; Create: a
/// new path and Content; Delete: an existing path; no traversal, no <c>.git/</c>, no excluded path, size cap) are checked against
/// the clone at the run's base commit by the pipeline's <c>EditSet</c> validator; an edit is never applied to a repository.
/// </summary>
/// <param name="Path">Repository-relative path with '/' separators.</param>
/// <param name="Kind">Modify, Create, Delete or ReplaceFile.</param>
/// <param name="Search">Modify only: the exact text to find.</param>
/// <param name="Replace">Modify only: the replacement text (may be empty).</param>
/// <param name="Content">Create and ReplaceFile: the whole content of the file.</param>
public sealed record ProposedEdit(string Path, EditKind Kind, string? Search, string? Replace, string? Content);
