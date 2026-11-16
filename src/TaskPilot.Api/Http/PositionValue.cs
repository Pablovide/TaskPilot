using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Api.Http;

/// <summary>Converts the contract's <c>double</c> position to the domain's <c>decimal</c> (K5, A10).</summary>
public static class PositionValue
{
    public const string Field = "position";

    private static readonly DomainError Invalid = new(
        ProblemResponses.ValidationCode,
        "position must be a finite number within the decimal range.",
        ErrorType.Validation);

    /// <summary>
    /// Absent (<c>null</c>) stays <c>null</c>. NaN, +/-Infinity and values outside the <c>decimal</c> range fail with a
    /// <c>Validation.Failed</c> error; answer it with <c>error.ToProblem(http, PositionValue.Field)</c>.
    /// </summary>
    public static Result<decimal?> Parse(double? position)
    {
        if (position is not { } value)
        {
            return Result.Success<decimal?>(null);
        }

        // decimal.MaxValue is not exactly representable as a double: compare in double space with the rounded bounds.
        if (!double.IsFinite(value) || value > (double)decimal.MaxValue || value < (double)decimal.MinValue)
        {
            return Result.Failure<decimal?>(Invalid);
        }

        try
        {
            return Result.Success<decimal?>((decimal)value);
        }
        catch (OverflowException)
        {
            return Result.Failure<decimal?>(Invalid);
        }
    }
}
