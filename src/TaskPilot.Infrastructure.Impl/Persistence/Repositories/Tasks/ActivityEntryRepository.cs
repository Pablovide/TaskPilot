using Microsoft.EntityFrameworkCore;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Tasks.Activity;

namespace TaskPilot.Infrastructure.Persistence.Repositories.Tasks;

internal sealed class ActivityEntryRepository(TaskPilotDbContext context) : IActivityEntryRepository
{
    public async Task AddAsync(ActivityEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        await context.Set<ActivityEntry>().AddAsync(entry, cancellationToken);
    }

    public async Task<IReadOnlyList<ActivityEntry>> GetByTaskAsync(
        TaskItemId taskItemId,
        int skip = 0,
        int take = 50,
        CancellationToken cancellationToken = default) =>
        await context.Set<ActivityEntry>()
            .AsNoTracking()
            .Where(e => e.TaskItemId == taskItemId)
            .OrderByDescending(e => e.OccurredAt)
            .ThenByDescending(e => e.Type)
            .ThenByDescending(e => e.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);
}
