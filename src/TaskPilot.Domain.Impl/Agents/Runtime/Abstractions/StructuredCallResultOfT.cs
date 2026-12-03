namespace TaskPilot.Domain.Agents.Runtime.Abstractions;

/// <summary>
/// The result of <see cref="IStructuredCallHelper.CallAsync{T}"/>: a validated value, or the terminal outcome the run must end
/// with (C4). Never both.
/// </summary>
public sealed record StructuredCallResult<T>
{
    private readonly T? _value;
    private readonly AgentRunOutcome? _outcome;

    internal StructuredCallResult(T? value, AgentRunOutcome? outcome, int attempts)
    {
        _value = value;
        _outcome = outcome;
        Attempts = attempts;
    }

    public bool IsSuccess => _outcome is null;

    /// <summary>How many provider attempts were made (1 to 3 for an invalid-output loop, more with provider retries).</summary>
    public int Attempts { get; }

    public T Value => IsSuccess ? _value! : throw new InvalidOperationException("A failed call has no value.");

    /// <summary>The Failed / Escalated outcome of C4; never Succeeded.</summary>
    public AgentRunOutcome Outcome => _outcome ?? throw new InvalidOperationException("A successful call has no terminal outcome.");
}
