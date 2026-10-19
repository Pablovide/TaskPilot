using System.Collections.Concurrent;
using System.Reflection;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Infrastructure.Persistence.Conventions;

namespace TaskPilot.Infrastructure.Persistence;

public sealed class EfUnitOfWork(TaskPilotDbContext dbContext) : IUnitOfWork
{
    private static readonly ConcurrentDictionary<Type, MethodInfo> ClearEventsMethods = new();

    // DECISION: the domain declares no concurrency error, so DbUpdateConcurrencyException is not translated and
    // propagates to the caller. Add the mapping here once the domain defines one.
    // DECISION: events are cleared right after a successful save because nothing dispatches them yet. A future
    // dispatcher must collect them before this point (e.g. from the change tracker inside SaveChangesAsync).
    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var saved = await dbContext.SaveChangesAsync(cancellationToken);

        foreach (var entry in dbContext.ChangeTracker.Entries().Where(e => AggregateRootConvention.IsAggregateRoot(e.Metadata.ClrType)))
        {
            ClearEventsMethods
                .GetOrAdd(entry.Metadata.ClrType, type => type.GetMethod(nameof(AggregateRoot<Guid>.ClearDomainEvents))!)
                .Invoke(entry.Entity, null);
        }

        return saved;
    }
}
