using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Infrastructure.Ai;

/// <summary>A client whose every call fails with one fixed error and never touches the network (Commercial until phase 2, unusable endpoint).</summary>
internal sealed class FailingLlmClient(DomainError error) : ILlmClient
{
    public Task<LlmResult<T>> CompleteAsync<T>(LlmRequest request, CancellationToken cancellationToken) =>
        Task.FromResult(LlmResult.Fail<T>(error));
}
