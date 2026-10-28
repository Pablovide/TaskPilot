using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Common.ValueObjects;

public sealed record TokenUsage
{
    private TokenUsage(long input, long output)
    {
        Input = input;
        Output = output;
    }

    public static TokenUsage Zero { get; } = new(0, 0);

    public long Input { get; }

    public long Output { get; }

    public long Total => Input + Output;

    public static Result<TokenUsage> Create(long input, long output)
    {
        if (input < 0 || output < 0)
        {
            return Result.Failure<TokenUsage>(CommonErrors.TokenUsageNegative);
        }

        if (input > long.MaxValue - output)
        {
            return Result.Failure<TokenUsage>(CommonErrors.TokenUsageOverflow);
        }

        return Result.Success(new TokenUsage(input, output));
    }

    /// <summary>Sums two usages. Throws <see cref="OverflowException"/> when the sum leaves the long range.</summary>
    public TokenUsage Add(TokenUsage other)
    {
        ArgumentNullException.ThrowIfNull(other);

        return new TokenUsage(checked(Input + other.Input), checked(Output + other.Output));
    }
}
