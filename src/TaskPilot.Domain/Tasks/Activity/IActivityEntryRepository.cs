using TaskPilot.Domain.Common.Ids;

namespace TaskPilot.Domain.Tasks.Activity;

public interface IActivityEntryRepository
{
    Task AddAsync(ActivityEntry entry, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ActivityEntry>> GetByTaskAsync(
        TaskItemId taskItemId,
        int skip = 0,
        int take = 50,
        CancellationToken cancellationToken = default);
}
