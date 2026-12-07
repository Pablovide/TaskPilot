using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Tasks.TaskItems;

public sealed record BlockReason
{
    private BlockReason(string text, DateTimeOffset at, bool setByAgent)
    {
        Text = text;
        At = at;
        SetByAgent = setByAgent;
    }

    public string Text { get; }

    public DateTimeOffset At { get; }

    /// <summary>True when the agent set the block (ADR 0138): a pipeline retry may clear only such a block.</summary>
    public bool SetByAgent { get; }

    public static Result<BlockReason> Create(string? text, DateTimeOffset at, bool setByAgent = false) =>
        string.IsNullOrWhiteSpace(text)
            ? Result.Failure<BlockReason>(TaskErrors.BlockReasonRequired)
            : Result.Success(new BlockReason(text.Trim(), at, setByAgent));
}
