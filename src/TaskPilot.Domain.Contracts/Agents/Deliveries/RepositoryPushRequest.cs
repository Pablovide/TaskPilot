using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Domain.Agents.Deliveries;

/// <summary>
/// The one commit of a delivery (G4). Every member comes from stored data, so each attempt builds the same commit id.
/// </summary>
/// <param name="Target">Where it goes.</param>
/// <param name="BaseCommit">The parent of the commit; the branch must be there, or not exist.</param>
/// <param name="Changes">The net changes of <see cref="IDeliveryChangeBuilder"/>.</param>
/// <param name="Subject">The frozen subject of the delivery.</param>
/// <param name="AgentRunId">For the line <c>Agent run: &lt;id&gt;</c> of the message.</param>
/// <param name="Model">For the line <c>Model: &lt;model&gt;</c>; left out when null.</param>
/// <param name="CommittedAt">Author and committer date: the <c>CreatedAt</c> of the proposal. The writer converts it to UTC (C2).</param>
public sealed record RepositoryPushRequest(
    RepositoryPushTarget Target,
    CommitSha BaseCommit,
    IReadOnlyList<DeliveryChange> Changes,
    CommitSubject Subject,
    AgentRunId AgentRunId,
    string? Model,
    DateTimeOffset CommittedAt);
