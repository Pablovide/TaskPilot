using System.Globalization;
using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Common.ValueObjects;

public readonly record struct Score
{
    private static readonly int[] Allowed = [1, 2, 3, 5, 8, 13];

    private Score(int value)
    {
        Value = value;
    }

    public static IReadOnlyList<int> AllowedValues => Allowed;

    public int Value { get; }

    public static Result<Score> Create(int value) =>
        Array.IndexOf(Allowed, value) < 0
            ? Result.Failure<Score>(CommonErrors.ScoreInvalid)
            : Result.Success(new Score(value));

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
