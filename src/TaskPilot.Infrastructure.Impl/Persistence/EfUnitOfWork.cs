using System.Collections.Concurrent;
using System.Reflection;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Infrastructure.Persistence.Conventions;

namespace TaskPilot.Infrastructure.Persistence;

public sealed class EfUnitOfWork(TaskPilotDbContext dbContext, IDomainEventDispatcher domainEventDispatcher) : IUnitOfWork
{
    // DECISION: handlers may mutate aggregates and raise further events; dispatch repeats until no new event appears, capped
    // so a handler cycle fails loudly instead of looping forever.
    private const int MaxDispatchRounds = 10;

    private static readonly ConcurrentDictionary<Type, MethodInfo> ClearEventsMethods = new();
    private static readonly ConcurrentDictionary<Type, PropertyInfo> DomainEventsProperties = new();

    // DECISION: the domain declares no concurrency error, so DbUpdateConcurrencyException is not translated and
    // propagates to the caller. Add the mapping here once the domain defines one.
    // Order (docs/architecture/messaging.md): dispatch events to in-process handlers, save everything (aggregates plus
    // handler changes) in one SaveChanges, then clear events. Events stay on the aggregates if dispatch or save fails.
    // Integration messages (IAgentRunDispatcher) are published by the caller after this method returns, never inside it.
    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var dispatched = new HashSet<IDomainEvent>(ReferenceEqualityComparer.Instance);

        for (var round = 0; ; round++)
        {
            var pending = CollectDomainEvents().Where(e => !dispatched.Contains(e)).ToList();
            if (pending.Count == 0)
            {
                break;
            }

            if (round == MaxDispatchRounds)
            {
                throw new InvalidOperationException(
                    $"Domain events still being raised after {MaxDispatchRounds} dispatch rounds; check handlers for a cycle.");
            }

            await domainEventDispatcher.DispatchAsync(pending, cancellationToken);
            dispatched.UnionWith(pending);
        }

        var saved = await dbContext.SaveChangesAsync(cancellationToken);

        foreach (var entity in TrackedAggregateRoots())
        {
            ClearEventsMethods
                .GetOrAdd(entity.GetType(), type => type.GetMethod(nameof(AggregateRoot<Guid>.ClearDomainEvents))!)
                .Invoke(entity, null);
        }

        return saved;
    }

    private List<IDomainEvent> CollectDomainEvents() =>
        [.. TrackedAggregateRoots().SelectMany(entity => (IEnumerable<IDomainEvent>)DomainEventsProperties
            .GetOrAdd(entity.GetType(), type => type.GetProperty(nameof(AggregateRoot<Guid>.DomainEvents))!)
            .GetValue(entity)!)];

    private List<object> TrackedAggregateRoots() =>
        [.. dbContext.ChangeTracker.Entries()
            .Where(e => AggregateRootConvention.IsAggregateRoot(e.Metadata.ClrType))
            .Select(e => e.Entity)];
}
