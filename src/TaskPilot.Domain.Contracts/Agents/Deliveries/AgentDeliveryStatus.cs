namespace TaskPilot.Domain.Agents.Deliveries;

/// <summary>Where the delivery of a run stands (G1). Delivered and Conflict are final; Failed only leaves through a manual retry.</summary>
public enum AgentDeliveryStatus
{
    /// <summary>Nothing is known to be on the remote yet.</summary>
    Pending = 0,

    /// <summary>The commit is on the remote; the pull request is still to do (or failed, see the failure code).</summary>
    Pushed = 1,

    /// <summary>The commit is on the remote and the pull request exists, or the host has no adapter.</summary>
    Delivered = 2,

    /// <summary>The branch moved while the agent worked; the way out is a new run.</summary>
    Conflict = 3,

    /// <summary>The attempt ended with an error that a person must look at.</summary>
    Failed = 4,
}
