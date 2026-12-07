namespace TaskPilot.Domain.Agents.Llm;

/// <summary>The commit a pipeline run reads the repository at (C11).</summary>
/// <param name="Commit">The full commit id, 40 lowercase hex characters.</param>
/// <param name="Branch">The branch whose head <paramref name="Commit"/> is: the working branch when the clone has it, else the default branch.</param>
/// <param name="DefaultBranch">The default branch of the linked repository.</param>
public sealed record RepositoryBase(string Commit, string Branch, string DefaultBranch);
