using Microsoft.EntityFrameworkCore;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Infrastructure.Persistence.Repositories.Tasks;

internal sealed class TaskItemRepository(TaskPilotDbContext context) : ITaskItemRepository
{
    public Task<TaskItem?> GetByIdAsync(TaskItemId id, CancellationToken cancellationToken = default) =>
        WholeAggregate().FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

    public async Task AddAsync(TaskItem taskItem, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(taskItem);
        await context.Set<TaskItem>().AddAsync(taskItem, cancellationToken);
    }

    public Task UpdateAsync(TaskItem taskItem, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(taskItem);

        // DECISION: a tracked aggregate is left to change detection so children added through its collections are
        // INSERTed; Update() would mark them Modified. A detached root (for example from the untracked GetByProjectAsync) has
        // no loaded row version, so it is refused instead of attached (review 1 R1-06).
        DetachedAggregate.ThrowIfDetached(context, taskItem);
        return Task.CompletedTask;
    }

    // DECISION: board listing returns read-only (untracked) task roots without child collections, ordered by the
    // fractional Position then Number; callers that act on a task load the whole aggregate with GetByIdAsync.
    public async Task<IReadOnlyList<TaskItem>> GetByProjectAsync(
        ProjectId projectId,
        TaskStatus? status = null,
        CancellationToken cancellationToken = default)
    {
        var query = context.Set<TaskItem>().AsNoTracking().Where(t => t.ProjectId == projectId);
        if (status is { } value)
        {
            query = query.Where(t => t.Status == value);
        }

        return await query.OrderBy(t => t.Position).ThenBy(t => t.Number).ToListAsync(cancellationToken);
    }

    // DECISION: a scalar MAX over the Position column; null for an empty column (the caller picks the first position).
    public async Task<decimal?> GetMaxPositionAsync(
        ProjectId projectId,
        TaskStatus status,
        CancellationToken cancellationToken = default) =>
        await context.Set<TaskItem>().AsNoTracking()
            .Where(t => t.ProjectId == projectId && t.Status == status)
            .Select(t => (decimal?)t.Position)
            .MaxAsync(cancellationToken);

    public Task<TaskItem?> GetByNumberAsync(
        ProjectId projectId,
        TaskNumber number,
        CancellationToken cancellationToken = default) =>
        WholeAggregate().FirstOrDefaultAsync(t => t.ProjectId == projectId && t.Number == number, cancellationToken);

    private IQueryable<TaskItem> WholeAggregate() =>
        context.Set<TaskItem>()
            .Include(t => t.Comments.OrderBy(c => c.CreatedAt))
            .Include(t => t.Attachments)
            .Include(t => t.Links)
            .Include(t => t.Reassignments.OrderBy(r => r.At))
            .Include(t => t.Checkpoints)
            .Include(t => t.Summaries.OrderBy(s => s.At))
            .AsSplitQuery();
}
