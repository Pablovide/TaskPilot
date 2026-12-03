using System.Linq.Expressions;

namespace TaskPilot.Domain.Agents.Runs;

/// <summary>
/// The stale-run predicate of <see cref="IAgentRunRepository.GetStaleAsync"/> (R5, C6), kept in the domain so the repository
/// translates exactly the rule the tests check: Queued with <c>QueuedAt &lt; queuedBefore</c>, or Running with
/// <c>coalesce(LastHeartbeatAt, StartedAt) &lt; heartbeatBefore</c>.
/// </summary>
public static class AgentRunStaleness
{
    public static Expression<Func<AgentRun, bool>> Predicate(DateTimeOffset queuedBefore, DateTimeOffset heartbeatBefore) =>
        run => (run.Status == AgentRunStatus.Queued && run.QueuedAt < queuedBefore)
            || (run.Status == AgentRunStatus.Running && (run.LastHeartbeatAt ?? run.StartedAt) < heartbeatBefore);
}
