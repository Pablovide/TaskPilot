using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;

namespace TaskPilot.Domain.Agents.Runtime;

/// <summary>A fresh read of the run's row in a scope of its own (cancellation watcher, heartbeat, conflict refresh).</summary>
internal sealed record AgentRunSnapshot(AgentRunStatus Status, int Attempt, UserId? CancellationRequestedBy, long Version)
{
    public bool IsCancellationRequested => CancellationRequestedBy is not null;
}
