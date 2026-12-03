namespace TaskPilot.Domain.Agents.Runtime;

/// <summary>What one delivery of <c>RunAgentRun</c> came to; <see cref="AgentRunAck.For"/> turns it into the broker action.</summary>
public enum AgentRunExecutionResult
{
    /// <summary>The run reached a terminal state and it is committed.</summary>
    Finished = 0,

    /// <summary>Stale, duplicate or obsolete delivery (attempt mismatch, terminal run, live run elsewhere): nothing changed.</summary>
    Ignored = 1,

    /// <summary>The host is stopping: the run stays Running and redelivery or the sweeper recovers it; never marked Failed.</summary>
    HostStopping = 2,

    /// <summary>Attempts are used up (<c>AgentRunDeliveryDecision.DeadLetter</c>): mark the run failed, then dead-letter.</summary>
    DeadLetter = 3,

    /// <summary>The message names a run that does not exist: dead-letter it.</summary>
    UnknownRun = 4,
}
