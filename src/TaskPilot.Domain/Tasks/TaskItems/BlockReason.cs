using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Tasks.TaskItems;

public sealed record BlockReason
{
    private BlockReason(string text, DateTimeOffset at)
    {
        Text = text;
        At = at;
    }

    public string Text { get; }

    public DateTimeOffset At { get; }

    public static Result<BlockReason> Create(string? text, DateTimeOffset at) =>
        string.IsNullOrWhiteSpace(text)
            ? Result.Failure<BlockReason>(TaskErrors.BlockReasonRequired)
            : Result.Success(new BlockReason(text.Trim(), at));
}
