using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Agents.Llm;

public interface ILlmClient
{
    Task<Result<LlmCompletion<T>>> CompleteAsync<T>(LlmRequest request, CancellationToken cancellationToken);
}
