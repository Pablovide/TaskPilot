using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Primitives;

namespace TaskPilot.Infrastructure.Messaging;

/// <summary>
/// Runs the in-process handlers of each domain event inside the caller's unit of work (ADR 0086). Handlers are resolved from the
/// CURRENT scope, so their repositories share the DbContext of the aggregate and their writes commit in the same SaveChanges.
/// Events are handled in the order received; handlers of one event run one after another in registration order. A failed Result
/// is logged (Warning: event type, handler type, error code, never the payload) and ignored; an exception propagates, so
/// EfUnitOfWork saves nothing.
/// DECISION: idempotency is structural, not checked here: EfUnitOfWork never dispatches the same event instance twice (reference
/// set across its rounds), and handlers only add new entries and never re-raise the event they handle.
/// </summary>
public sealed partial class InProcessDomainEventDispatcher(IServiceProvider services, ILogger<InProcessDomainEventDispatcher> logger)
    : IDomainEventDispatcher
{
    // One closed invoker per runtime event type: the generic types are built once, never per call.
    private static readonly ConcurrentDictionary<Type, HandlerInvoker> Invokers = new();

    public async Task DispatchAsync(IReadOnlyCollection<IDomainEvent> domainEvents, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvents);

        foreach (var domainEvent in domainEvents)
        {
            var invoker = Invokers.GetOrAdd(domainEvent.GetType(), CreateInvoker);
            await invoker.InvokeAsync(services, domainEvent, this, cancellationToken);
        }
    }

    private static HandlerInvoker CreateInvoker(Type eventType) =>
        (HandlerInvoker)Activator.CreateInstance(typeof(HandlerInvoker<>).MakeGenericType(eventType))!;

    [LoggerMessage(
        EventId = 1,
        Level = LogLevel.Warning,
        Message = "Domain event handler failed: event {EventType}, handler {HandlerType}, error {ErrorCode}")]
    private partial void LogHandlerFailed(string eventType, string handlerType, string errorCode);

    private abstract class HandlerInvoker
    {
        public abstract Task InvokeAsync(
            IServiceProvider services, IDomainEvent domainEvent, InProcessDomainEventDispatcher owner, CancellationToken cancellationToken);
    }

    private sealed class HandlerInvoker<TEvent> : HandlerInvoker
        where TEvent : IDomainEvent
    {
        public override async Task InvokeAsync(
            IServiceProvider services, IDomainEvent domainEvent, InProcessDomainEventDispatcher owner, CancellationToken cancellationToken)
        {
            var typed = (TEvent)domainEvent;

            foreach (var handler in services.GetServices<IDomainEventHandler<TEvent>>())
            {
                var result = await handler.HandleAsync(typed, cancellationToken);
                if (result.IsFailure)
                {
                    owner.LogHandlerFailed(typeof(TEvent).Name, handler.GetType().Name, result.Error.Code);
                }
            }
        }
    }
}
