using System.Globalization;
using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Common.ValueObjects;

public readonly record struct TaskNumber
{
    private TaskNumber(int value)
    {
        Value = value;
    }

    public int Value { get; }

    public static Result<TaskNumber> Create(int value) =>
        value < 1
            ? Result.Failure<TaskNumber>(CommonErrors.TaskNumberInvalid)
            : Result.Success(new TaskNumber(value));

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
