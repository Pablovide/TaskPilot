namespace TaskPilot.Domain.Agents.Llm;

/// <summary>A file included in a repository context: its repository-relative path, the tokens it took and whether it was cut.</summary>
public sealed record RepositoryContextFile(string Path, int Tokens, bool Truncated);
