using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Agents.Llm;

/// <summary>
/// Outcome of one provider attempt: a <see cref="LlmCompletion{T}"/> or an <see cref="LlmFailure"/> (never both). It replaces
/// <c>Result&lt;LlmCompletion&lt;T&gt;&gt;</c> on <see cref="ILlmClient"/> because a plain Result only carries a DomainError and the
/// raw text of an invalid output has to reach the caller (ADR 0094). Callers that only need the error use <see cref="ToResult"/>.
/// </summary>
public sealed class LlmResult<T>
{
    private readonly LlmCompletion<T>? _completion;
    private readonly LlmFailure? _failure;

    internal LlmResult(LlmCompletion<T>? completion, LlmFailure? failure)
    {
        _completion = completion;
        _failure = failure;
    }

    public bool IsSuccess => _completion is not null;

    public bool IsFailure => !IsSuccess;

    public LlmCompletion<T> Completion => _completion
        ?? throw new InvalidOperationException("The completion of a failed result cannot be accessed.");

    public LlmFailure Failure => _failure
        ?? throw new InvalidOperationException("A successful result has no failure.");

    public DomainError Error => Failure.Error;

    /// <summary>Drops the failure metadata, keeping the error.</summary>
    public Result<LlmCompletion<T>> ToResult() =>
        IsSuccess ? Result.Success(Completion) : Result.Failure<LlmCompletion<T>>(Error);
}
