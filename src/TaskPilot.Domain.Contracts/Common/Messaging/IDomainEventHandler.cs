using TaskPilot.Domain.Common.Primitives;

namespace TaskPilot.Domain.Common.Messaging;

#pragma warning disable CA1711 // Contract name is specified by the domain design.
public interface IDomainEventHandler<in TDomainEvent> where TDomainEvent : IDomainEvent
{
    Task HandleAsync(TDomainEvent domainEvent, CancellationToken cancellationToken = default);
}
#pragma warning restore CA1711
