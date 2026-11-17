using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tasks.TaskItems;

public interface ITaskItemRepository
{
    Task<TaskItem?> GetByIdAsync(TaskItemId id, CancellationToken cancellationToken = default);

    Task AddAsync(TaskItem taskItem, CancellationToken cancellationToken = default);

    Task UpdateAsync(TaskItem taskItem, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TaskItem>> GetByProjectAsync(
        ProjectId projectId,
        TaskStatus? status = null,
        CancellationToken cancellationToken = default);

    /// <summary>Highest <see cref="TaskItem.Position"/> in the column, or <c>null</c> when the column is empty.</summary>
    Task<decimal?> GetMaxPositionAsync(
        ProjectId projectId,
        TaskStatus status,
        CancellationToken cancellationToken = default);

    Task<TaskItem?> GetByNumberAsync(
        ProjectId projectId,
        TaskNumber number,
        CancellationToken cancellationToken = default);
}
