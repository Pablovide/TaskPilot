using Microsoft.EntityFrameworkCore;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;

namespace TaskPilot.Infrastructure.Persistence.Repositories.Agents;

internal sealed class AgentRunRepository(TaskPilotDbContext context) : IAgentRunRepository
{
    public Task<AgentRun?> GetByIdAsync(AgentRunId id, CancellationToken cancellationToken = default) =>
        context.Set<AgentRun>()
            .Include(r => r.Stages.OrderBy(s => s.At))
            .Include(r => r.Proposal)
            .AsSplitQuery()
            .SingleOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task AddAsync(AgentRun run, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);
        await context.Set<AgentRun>().AddAsync(run, cancellationToken);
    }

    // DECISION: same as RefinementRoundRepository.UpdateAsync: tracked runs rely on change detection so that new
    // stages and the proposal are inserted; a detached run (no loaded row version) is refused (review 1 R1-06).
    public Task UpdateAsync(AgentRun run, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);
        DetachedAggregate.ThrowIfDetached(context, run);
        return Task.CompletedTask;
    }

    public Task RemoveAsync(AgentRun run, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);
        context.Set<AgentRun>().Remove(run);
        return Task.CompletedTask;
    }

    public async Task<IReadOnlyList<AgentRun>> GetActiveByTaskAsync(TaskItemId taskItemId, CancellationToken cancellationToken = default) =>
        await context.Set<AgentRun>()
            .Include(r => r.Stages.OrderBy(s => s.At))
            .Include(r => r.Proposal)
            .AsSplitQuery()
            .Where(r => r.TaskItemId == taskItemId && (r.Status == AgentRunStatus.Queued || r.Status == AgentRunStatus.Running))
            .OrderBy(r => r.QueuedAt)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<AgentRun>> GetByTaskAsync(TaskItemId taskItemId, CancellationToken cancellationToken = default) =>
        await context.Set<AgentRun>()
            .AsNoTracking()
            .Include(r => r.Stages.OrderBy(s => s.At))
            .Include(r => r.Proposal)
            .AsSplitQuery()
            .Where(r => r.TaskItemId == taskItemId)
            .OrderByDescending(r => r.QueuedAt)
            .ToListAsync(cancellationToken);

    // Tracked (the sweeper changes and saves them); oldest QueuedAt first, served by the (Status, QueuedAt) index.
    public async Task<IReadOnlyList<AgentRun>> GetStaleAsync(
        DateTimeOffset queuedBefore,
        DateTimeOffset heartbeatBefore,
        int max,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(max, 1);

        return await StaleQuery(queuedBefore, heartbeatBefore, max)
            .Include(r => r.Stages.OrderBy(s => s.At))
            .Include(r => r.Proposal)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
    }

    internal IQueryable<AgentRun> StaleQuery(DateTimeOffset queuedBefore, DateTimeOffset heartbeatBefore, int max) =>
        context.Set<AgentRun>()
            .Where(AgentRunStaleness.Predicate(queuedBefore, heartbeatBefore))
            .OrderBy(r => r.QueuedAt)
            .ThenBy(r => r.Id)
            .Take(max);
}
