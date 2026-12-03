using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Agents.Llm;

/// <summary>A request for a bounded context of a project's linked repository (3.5b G7). It names no path of the clone store.</summary>
public sealed record RepositoryContextRequest
{
    // DECISION (3.5b, ADR 0105): upper bounds so a caller bug cannot ask for an unbounded context or hint list.
    public const int MaxTokenBudget = 200_000;
    public const int MaxPathHints = 100;

    private RepositoryContextRequest(
        ProjectId projectId, BranchName? branch, string query, int tokenBudget, IReadOnlyList<string> pathHints)
    {
        ProjectId = projectId;
        Branch = branch;
        Query = query;
        TokenBudget = tokenBudget;
        PathHints = pathHints;
    }

    public ProjectId ProjectId { get; }

    /// <summary>Null means the default branch of the link.</summary>
    public BranchName? Branch { get; }

    public string Query { get; }

    public int TokenBudget { get; }

    /// <summary>Repository-relative paths with '/' separators: files or folders the caller expects to matter. Never null.</summary>
    public IReadOnlyList<string> PathHints { get; }

    public static Result<RepositoryContextRequest> Create(
        ProjectId projectId, string? branch, string? query, int tokenBudget, IReadOnlyList<string>? pathHints = null)
    {
        if (projectId.Value == Guid.Empty || string.IsNullOrWhiteSpace(query) || tokenBudget is <= 0 or > MaxTokenBudget
            || pathHints?.Count > MaxPathHints)
        {
            return Result.Failure<RepositoryContextRequest>(LlmErrors.InvalidRequest);
        }

        BranchName? branchName = null;
        if (branch is not null)
        {
            var parsed = BranchName.Create(branch);
            if (parsed.IsFailure)
            {
                return Result.Failure<RepositoryContextRequest>(CommonErrors.BranchNameInvalid);
            }

            branchName = parsed.Value;
        }

        var hints = new List<string>(pathHints?.Count ?? 0);
        foreach (var hint in pathHints ?? [])
        {
            var normalized = hint?.Replace('\\', '/');
            if (!IsRelativePath(normalized))
            {
                return Result.Failure<RepositoryContextRequest>(LlmErrors.InvalidRequest);
            }

            hints.Add(normalized!);
        }

        return Result.Success(new RepositoryContextRequest(projectId, branchName, query, tokenBudget, hints.AsReadOnly()));
    }

    // Rejects rooted paths ("/x", "//server/share"), drive paths ("C:x"), parent segments and control characters.
    private static bool IsRelativePath(string? path) =>
        !string.IsNullOrWhiteSpace(path)
        && path[0] != '/'
        && !(path.Length > 1 && char.IsAsciiLetter(path[0]) && path[1] == ':')
        && !path.Any(char.IsControl)
        && !path.Split('/').Contains("..");
}
