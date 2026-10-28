using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Agents.Llm;

public sealed record RepositoryContextRequest
{
    private RepositoryContextRequest(string repositoryPath, string query, int tokenBudget)
    {
        RepositoryPath = repositoryPath;
        Query = query;
        TokenBudget = tokenBudget;
    }

    public string RepositoryPath { get; }
    public string Query { get; }
    public int TokenBudget { get; }

    public static Result<RepositoryContextRequest> Create(string? repositoryPath, string? query, int tokenBudget) =>
        string.IsNullOrWhiteSpace(repositoryPath) || string.IsNullOrWhiteSpace(query) || tokenBudget <= 0
            ? Result.Failure<RepositoryContextRequest>(LlmErrors.InvalidRequest)
            : Result.Success(new RepositoryContextRequest(repositoryPath, query, tokenBudget));
}
