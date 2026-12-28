using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Agents.Llm;

/// <summary>Bounded, read-only access to a project's linked repository for the agents (ADR 0023, 0105, 0109).</summary>
public interface IRepositoryContextProvider
{
    /// <summary>
    /// Fails with <c>Projects.RepositoryNotSynced</c> when there is no successfully synced clone and with
    /// <c>Projects.BranchNotFound</c> when the requested branch is not in it. The same commit and request give the same result.
    /// </summary>
    Task<Result<RepositoryContextResult>> GetContextAsync(RepositoryContextRequest request, CancellationToken cancellationToken);
}
