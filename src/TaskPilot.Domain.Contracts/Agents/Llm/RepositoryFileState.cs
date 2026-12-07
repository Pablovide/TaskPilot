namespace TaskPilot.Domain.Agents.Llm;

/// <summary>One path read at a commit (C11). <see cref="Content"/> is set only when <see cref="Status"/> is Present.</summary>
/// <param name="Path">The path as asked (repository-relative, '/' separators).</param>
/// <param name="Status">What the reader found.</param>
/// <param name="Content">The file text when Present; untrusted repository data.</param>
public sealed record RepositoryFileState(string Path, FileStatus Status, string? Content);
