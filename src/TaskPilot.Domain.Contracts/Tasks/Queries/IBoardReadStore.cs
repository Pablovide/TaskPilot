namespace TaskPilot.Domain.Tasks.Queries;

public interface IBoardReadStore
{
    Task<BoardReadModel?> GetForUserAsync(Guid projectId, Guid userId, bool isAdmin, CancellationToken cancellationToken);
}
