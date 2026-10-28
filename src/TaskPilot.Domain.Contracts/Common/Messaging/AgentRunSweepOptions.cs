namespace TaskPilot.Domain.Common.Messaging;

public sealed record AgentRunSweepOptions(
    TimeSpan Interval,
    TimeSpan QueuedOlderThan,
    TimeSpan HeartbeatTimeout);
