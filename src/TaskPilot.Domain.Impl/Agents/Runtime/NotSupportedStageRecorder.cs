using TaskPilot.Domain.Agents.Runtime.Abstractions;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Agents.Runtime;

/// <summary>
/// Placeholder <see cref="IAgentRunStageRecorder"/> the executor passes until the pipeline runtime (3.8 WS2) implements stage
/// recording in <c>AgentRunSession</c>. The analyst never records stages, so nothing reaches it today.
/// </summary>
// DECISION (WS0): a throwing stub keeps the executor change for WS2 to one line instead of a half implementation here.
public sealed class NotSupportedStageRecorder : IAgentRunStageRecorder
{
    public static NotSupportedStageRecorder Instance { get; } = new();

    private NotSupportedStageRecorder()
    {
    }

    public Task<StageRecordResult> RecordAsync(StageRecord record, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Stage recording arrives with the pipeline runtime (task 3.8).");

    public Task<StageRecordResult> RecordBaseAsync(string baseCommit, BranchName? branch, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Stage recording arrives with the pipeline runtime (task 3.8).");
}
