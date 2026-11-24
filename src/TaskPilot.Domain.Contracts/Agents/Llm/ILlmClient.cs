namespace TaskPilot.Domain.Agents.Llm;

/// <summary>
/// Provider-neutral structured completion (ADR 0094). One call is exactly one provider attempt: the retry loop belongs to the
/// stage helper of task 3.6. Failures are values (<see cref="LlmResult{T}"/>); cancellation by the caller propagates as
/// <see cref="OperationCanceledException"/> and is never a failure value.
/// </summary>
public interface ILlmClient
{
    Task<LlmResult<T>> CompleteAsync<T>(LlmRequest request, CancellationToken cancellationToken);
}
