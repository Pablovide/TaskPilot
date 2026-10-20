using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Agents.Llm;

public interface IRepositoryContextProvider
{
    Task<Result<RepositoryContextResult>> GetContextAsync(RepositoryContextRequest request, CancellationToken cancellationToken);
}
