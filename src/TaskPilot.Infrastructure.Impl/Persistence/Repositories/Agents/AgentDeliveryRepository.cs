using Microsoft.EntityFrameworkCore;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Infrastructure.Persistence.Repositories.Agents;

internal sealed class AgentDeliveryRepository(TaskPilotDbContext context) : IAgentDeliveryRepository
{
    public Task<AgentDelivery?> GetByIdAsync(AgentDeliveryId id, CancellationToken cancellationToken = default) =>
        context.Set<AgentDelivery>().SingleOrDefaultAsync(d => d.Id == id, cancellationToken);

    public async Task AddAsync(AgentDelivery delivery, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(delivery);
        await context.Set<AgentDelivery>().AddAsync(delivery, cancellationToken);
    }

    // DECISION: same as AgentRunRepository.UpdateAsync: a tracked delivery relies on change detection, a detached one is refused.
    public Task UpdateAsync(AgentDelivery delivery, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(delivery);
        DetachedAggregate.ThrowIfDetached(context, delivery);
        return Task.CompletedTask;
    }

    public Task<AgentDelivery?> GetByRunAsync(AgentRunId runId, CancellationToken cancellationToken = default) =>
        context.Set<AgentDelivery>().SingleOrDefaultAsync(d => d.AgentRunId == runId, cancellationToken);

    public async Task<IReadOnlyList<AgentDelivery>> GetByTaskAsync(TaskItemId taskItemId, CancellationToken cancellationToken = default) =>
        await NewestOfTask(taskItemId).ToListAsync(cancellationToken);

    public Task<AgentDelivery?> GetLatestByTaskAsync(TaskItemId taskItemId, CancellationToken cancellationToken = default) =>
        NewestOfTask(taskItemId).FirstOrDefaultAsync(cancellationToken);

    public Task<AgentDelivery?> GetLatestPushAsync(
        RepositoryLinkId repositoryLinkId, BranchName branch, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(branch);
        return context.Set<AgentDelivery>()
            .AsNoTracking()
            .Where(d => d.RepositoryLinkId == repositoryLinkId && d.Branch == branch && d.PushedAt != null)
            .OrderByDescending(d => d.PushedAt)
            .FirstOrDefaultAsync(cancellationToken);
    }

    // Tracked (the sweep changes and saves them); the longest unchanged first, served by the (Status, UpdatedAt) index.
    public async Task<IReadOnlyList<AgentDelivery>> GetStaleAsync(
        DateTimeOffset changedBefore, int max, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(max, 1);
        return await context.Set<AgentDelivery>()
            .Where(AgentDeliveryStaleness.Predicate(changedBefore))
            .OrderBy(d => d.UpdatedAt)
            .ThenBy(d => d.Id)
            .Take(max)
            .ToListAsync(cancellationToken);
    }

    private IQueryable<AgentDelivery> NewestOfTask(TaskItemId taskItemId) =>
        context.Set<AgentDelivery>()
            .AsNoTracking()
            .Where(d => d.TaskItemId == taskItemId)
            .OrderByDescending(d => d.CreatedAt)
            .ThenByDescending(d => d.Id);
}
