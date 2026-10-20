using TaskPilot.Domain.Common.Primitives;

namespace TaskPilot.Domain.Common.Messaging;

public interface IDomainEventDispatcher
{
    Task DispatchAsync(IReadOnlyCollection<IDomainEvent> domainEvents, CancellationToken cancellationToken = default);
}
