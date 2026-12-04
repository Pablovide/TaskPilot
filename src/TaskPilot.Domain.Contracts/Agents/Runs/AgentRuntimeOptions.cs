namespace TaskPilot.Domain.Agents.Runs;

/// <summary>
/// Runtime settings of the agent executor (C9). Bound and validated by the Worker host from <c>Agents__RunTimeoutSeconds</c>,
/// <c>Agents__HeartbeatSeconds</c>, <c>Agents__CancellationPollSeconds</c> and <c>Agents__ProviderRetryDelaysSeconds</c>; the
/// defaults are the values of R2-R5.
/// </summary>
public sealed record AgentRuntimeOptions
{
    public static readonly TimeSpan DefaultRunTimeout = TimeSpan.FromSeconds(900);
    public static readonly TimeSpan DefaultHeartbeat = TimeSpan.FromSeconds(15);
    public static readonly TimeSpan DefaultCancellationPoll = TimeSpan.FromSeconds(2);

    /// <summary>The backoff before each provider retry (R3): 2 s, then 8 s; the count is the number of retries.</summary>
    public static readonly IReadOnlyList<TimeSpan> DefaultProviderRetryDelays = [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(8)];

    /// <summary>Default share of a call budget given to the task memory section (P4, C17): 15%.</summary>
    public const double DefaultMemoryShare = 0.15;

    public static AgentRuntimeOptions Default { get; } = new();

    /// <summary>Hard limit of one run, linked into the handler's cancellation token (R2).</summary>
    public TimeSpan RunTimeout { get; init; } = DefaultRunTimeout;

    /// <summary>How often the executor writes <see cref="AgentRun.LastHeartbeatAt"/> while Running (R5).</summary>
    public TimeSpan Heartbeat { get; init; } = DefaultHeartbeat;

    /// <summary>How often the cancellation watcher re-reads the run during a call (R5: at most every 2 s).</summary>
    public TimeSpan CancellationPoll { get; init; } = DefaultCancellationPoll;

    public IReadOnlyList<TimeSpan> ProviderRetryDelays { get; init; } = DefaultProviderRetryDelays;

    /// <summary>
    /// Share of each call budget given to the reserved <c>memory</c> prompt section (<c>Agents__Memory__Share</c>, C17), strictly
    /// between 0 and 1.
    /// </summary>
    public double MemoryShare { get; init; } = DefaultMemoryShare;

    /// <summary>Every problem of the configuration (empty when valid): every interval positive, the heartbeat shorter than the timeout.</summary>
    public IReadOnlyList<string> Validate()
    {
        var problems = new List<string>();
        RequirePositive(problems, RunTimeout, nameof(RunTimeout));
        RequirePositive(problems, Heartbeat, nameof(Heartbeat));
        RequirePositive(problems, CancellationPoll, nameof(CancellationPoll));
        if (ProviderRetryDelays is null)
        {
            problems.Add($"{nameof(ProviderRetryDelays)} is required.");
        }
        else if (ProviderRetryDelays.Any(d => d < TimeSpan.Zero))
        {
            problems.Add($"{nameof(ProviderRetryDelays)} cannot contain a negative delay.");
        }

        if (double.IsNaN(MemoryShare) || MemoryShare <= 0 || MemoryShare >= 1)
        {
            problems.Add($"{nameof(MemoryShare)} must be greater than 0 and less than 1.");
        }

        // DECISION: a heartbeat at or above the run timeout would make every long run look stale; refused.
        if (Heartbeat > TimeSpan.Zero && RunTimeout > TimeSpan.Zero && Heartbeat >= RunTimeout)
        {
            problems.Add($"{nameof(Heartbeat)} must be shorter than {nameof(RunTimeout)}.");
        }

        return problems;
    }

    /// <summary>
    /// The cross-check with the sweeper (review 1 R1-07): at least two heartbeats must fit in
    /// <see cref="Common.Messaging.AgentRunSweepOptions.HeartbeatTimeout"/>, otherwise one late beat makes the sweeper interrupt a
    /// healthy run. Empty when valid.
    /// </summary>
    public IReadOnlyList<string> ValidateAgainst(Common.Messaging.AgentRunSweepOptions sweep)
    {
        ArgumentNullException.ThrowIfNull(sweep);
        return Heartbeat > TimeSpan.Zero && sweep.HeartbeatTimeout > TimeSpan.Zero && Heartbeat * 2 > sweep.HeartbeatTimeout
            ? [$"{nameof(Heartbeat)} x 2 ({(Heartbeat * 2).TotalSeconds:0.###} s) must not exceed Sweep:{nameof(sweep.HeartbeatTimeout)} ({sweep.HeartbeatTimeout.TotalSeconds:0.###} s)."]
            : [];
    }

    private static void RequirePositive(List<string> problems, TimeSpan value, string name)
    {
        if (value <= TimeSpan.Zero)
        {
            problems.Add($"{name} must be greater than zero.");
        }
    }
}
