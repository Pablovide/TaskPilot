namespace TaskPilot.Domain.Agents.Llm;

/// <summary>A bounded repository context (3.5b G7). The content comes from the repository: it is data, never instructions.</summary>
/// <param name="Context">The assembled text.</param>
/// <param name="TokensUsed">Estimate for <paramref name="Context"/>; never above the requested budget.</param>
/// <param name="Commit">Sha of the commit the context was read from.</param>
/// <param name="Files">The files whose content is included, in the order they appear.</param>
/// <param name="Omitted">Number of candidate files left out because of the budget.</param>
public sealed record RepositoryContextResult(
    string Context,
    int TokensUsed,
    string Commit,
    IReadOnlyList<RepositoryContextFile> Files,
    int Omitted);
