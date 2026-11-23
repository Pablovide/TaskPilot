using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Tasks.Activity;

namespace TaskPilot.Domain.Tests.Tasks.Activity;

/// <summary>In-memory <see cref="IActivityEntryRepository"/>. Knob: <see cref="Entries"/> lists what <c>AddAsync</c> received, in order.</summary>
internal sealed class FakeActivityEntryRepository : IActivityEntryRepository
{
    public List<ActivityEntry> Entries { get; } = [];

    public Task AddAsync(ActivityEntry entry, CancellationToken cancellationToken = default)
    {
        Entries.Add(entry);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<ActivityEntry>> GetByTaskAsync(
        TaskItemId taskItemId, int skip = 0, int take = 50, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ActivityEntry>>(Entries.Where(e => e.TaskItemId == taskItemId).Skip(skip).Take(take).ToList());
}
