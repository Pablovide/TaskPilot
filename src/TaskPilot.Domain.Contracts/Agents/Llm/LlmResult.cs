using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Agents.Llm;

/// <summary>Factories of <see cref="LlmResult{T}"/> (same shape as <see cref="Result"/>).</summary>
public static class LlmResult
{
    public static LlmResult<T> Success<T>(LlmCompletion<T> completion)
    {
        ArgumentNullException.ThrowIfNull(completion);

        return new LlmResult<T>(completion, null);
    }

    public static LlmResult<T> Fail<T>(LlmFailure failure)
    {
        ArgumentNullException.ThrowIfNull(failure);

        return new LlmResult<T>(null, failure);
    }

    public static LlmResult<T> Fail<T>(DomainError error) => Fail<T>(LlmFailure.Of(error));
}
