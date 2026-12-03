namespace TaskPilot.Domain.Common.Messaging;

/// <summary>
/// Settings of the Worker's <c>AgentRunSweeper</c> (R5, C9), bound from <c>Agents__Sweep__IntervalSeconds</c>,
/// <c>Agents__Sweep__QueuedOlderThanSeconds</c> and <c>Agents__Sweep__HeartbeatTimeoutSeconds</c>.
/// </summary>
public sealed record AgentRunSweepOptions(
    TimeSpan Interval,
    TimeSpan QueuedOlderThan,
    TimeSpan HeartbeatTimeout)
{
    public static readonly TimeSpan DefaultInterval = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan DefaultQueuedOlderThan = TimeSpan.FromSeconds(120);
    public static readonly TimeSpan DefaultHeartbeatTimeout = TimeSpan.FromSeconds(60);

    public AgentRunSweepOptions()
        : this(DefaultInterval, DefaultQueuedOlderThan, DefaultHeartbeatTimeout)
    {
    }

    public static AgentRunSweepOptions Default { get; } = new();

    /// <summary>Every problem of the configuration (empty when valid): every interval must be positive.</summary>
    public IReadOnlyList<string> Validate()
    {
        var problems = new List<string>();
        RequirePositive(problems, Interval, nameof(Interval));
        RequirePositive(problems, QueuedOlderThan, nameof(QueuedOlderThan));
        RequirePositive(problems, HeartbeatTimeout, nameof(HeartbeatTimeout));
        return problems;
    }

    private static void RequirePositive(List<string> problems, TimeSpan value, string name)
    {
        if (value <= TimeSpan.Zero)
        {
            problems.Add($"{name} must be greater than zero.");
        }
    }
}
