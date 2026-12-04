namespace TaskPilot.Domain.Agents.Runtime.Abstractions;

/// <summary>Factories of <see cref="StructuredCallResult{T}"/>.</summary>
public static class StructuredCallResult
{
    public static StructuredCallResult<T> Success<T>(T value, int attempts)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentOutOfRangeException.ThrowIfLessThan(attempts, 1);
        return new(value, null, attempts);
    }

    public static StructuredCallResult<T> Terminal<T>(AgentRunOutcome outcome, int attempts)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        if (outcome.IsSuccess)
        {
            throw new ArgumentException("A terminal call result cannot be a success.", nameof(outcome));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(attempts);
        return new(default, outcome, attempts);
    }
}
