namespace TaskPilot.Domain.Agents.Deliveries;

/// <summary>The time limits of a delivery (C7), one value for the Api and the Worker.</summary>
/// <param name="StaleAfter">How long an open delivery may stay unchanged before it counts as lost.</param>
/// <param name="PullRequestLimit">How long one attempt may spend on the pull request, waits for a rate limit included.</param>
public sealed record AgentDeliveryTiming(TimeSpan StaleAfter, TimeSpan PullRequestLimit)
{
    /// <summary>Remote operations of one attempt: reading the head for a known commit (C15) and the push. Each has the push timeout, its retries included.</summary>
    public const int PushOperations = 2;

    public static readonly TimeSpan StaleMargin = TimeSpan.FromSeconds(120);

    public static readonly TimeSpan DefaultPullRequestLimit = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Derives the limits from the options. The longest attempt waits for a running sync to release the link (C13), reads and pushes
    /// (<see cref="PushOperations"/>) and then does the pull request.
    /// </summary>
    public static AgentDeliveryTiming From(TimeSpan pushTimeout, TimeSpan syncTimeout) => new(
        (pushTimeout * PushOperations) + syncTimeout + DefaultPullRequestLimit + StaleMargin, DefaultPullRequestLimit);
}
