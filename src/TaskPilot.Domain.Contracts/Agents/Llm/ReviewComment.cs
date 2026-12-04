namespace TaskPilot.Domain.Agents.Llm;

/// <summary>One reviewer remark (P6, C9); on a bounce the comments are the next implementer attempt's review feedback.</summary>
/// <param name="Path">The repository-relative path the note is about, or null for a general note.</param>
/// <param name="Note">The remark.</param>
public sealed record ReviewComment(string? Path, string Note);
