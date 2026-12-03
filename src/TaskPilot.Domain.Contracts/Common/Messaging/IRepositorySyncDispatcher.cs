namespace TaskPilot.Domain.Common.Messaging;

/// <summary>
/// Publishes the repository messages. Call it only after the unit of work has committed, never inside it
/// (docs/architecture/messaging.md). A broker failure throws.
/// </summary>
public interface IRepositorySyncDispatcher
{
    Task DispatchAsync(SyncRepository message, CancellationToken cancellationToken = default);

    Task DispatchAsync(DeleteRepositoryClone message, CancellationToken cancellationToken = default);
}
