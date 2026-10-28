using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Primitives;

namespace TaskPilot.Infrastructure.Persistence;

// Default until in-process handlers exist (task 2.7): events are collected by EfUnitOfWork and dropped after the save.
internal sealed class NoOpDomainEventDispatcher : IDomainEventDispatcher
{
    public Task DispatchAsync(IReadOnlyCollection<IDomainEvent> domainEvents, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
}
