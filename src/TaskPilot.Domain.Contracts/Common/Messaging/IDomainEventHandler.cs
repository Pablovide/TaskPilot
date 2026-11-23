using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Common.Messaging;

#pragma warning disable CA1711 // Contract name is specified by the domain design.
public interface IDomainEventHandler<in TDomainEvent> where TDomainEvent : IDomainEvent
{
    // A failed Result is a business failure: the dispatcher logs it and goes on. An exception aborts the unit of work (ADR 0086).
    Task<Result> HandleAsync(TDomainEvent domainEvent, CancellationToken cancellationToken = default);
}
#pragma warning restore CA1711
