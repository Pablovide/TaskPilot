using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Infrastructure.Persistence.Conventions;

namespace TaskPilot.Infrastructure.Persistence;

public sealed class EfUnitOfWork(TaskPilotDbContext dbContext, IDomainEventDispatcher domainEventDispatcher) : IOptimisticUnitOfWork
{
    // DECISION: handlers may mutate aggregates and raise further events; dispatch repeats until no new event appears, capped
    // so a handler cycle fails loudly instead of looping forever.
    private const int MaxDispatchRounds = 10;

    private static readonly ConcurrentDictionary<Type, MethodInfo> ClearEventsMethods = new();
    private static readonly ConcurrentDictionary<Type, PropertyInfo> DomainEventsProperties = new();

    // DECISION: the legacy SaveChangesAsync (seeder, auth) keeps propagating DbUpdateConcurrencyException; the Result-returning
    // methods below translate it to ConcurrencyErrors.PreconditionFailed so no EF type crosses the port (ADR 0070).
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

    public long GetLoadedVersion<TId>(AggregateRoot<TId> aggregate)
        where TId : notnull
    {
        ArgumentNullException.ThrowIfNull(aggregate);

        var entry = dbContext.Entry(aggregate);
        if (entry.State is EntityState.Detached or EntityState.Added)
        {
            throw new InvalidOperationException("The aggregate was not loaded from the store, so it has no version.");
        }

        return BinaryPrimitives.ReadInt64BigEndian(
            entry.Property<byte[]>(AggregateRootConvention.VersionPropertyName).OriginalValue!);
    }

    public async Task<Result> SaveChangesAsync<TId>(
        AggregateRoot<TId> aggregate, long expectedVersion, CancellationToken cancellationToken = default)
        where TId : notnull
    {
        ArgumentNullException.ThrowIfNull(aggregate);

        var entry = dbContext.Entry(aggregate);
        if (entry.State is EntityState.Detached or EntityState.Added)
        {
            throw new InvalidOperationException("The aggregate was not loaded from the store, so it has no version.");
        }

        // The expected version becomes the ORIGINAL value of the rowversion token: the UPDATE ... WHERE Version = @expected
        // matches no row when another writer got there first.
        // DECISION: a root that change detection sees as Unchanged would issue no UPDATE and so no check; every task command
        // sets UpdatedAt, which makes it Modified. The service layer relies on that.
        var version = new byte[sizeof(long)];
        BinaryPrimitives.WriteInt64BigEndian(version, expectedVersion);
        entry.Property<byte[]>(AggregateRootConvention.VersionPropertyName).OriginalValue = version;

        return await SaveCheckedAsync(cancellationToken);
    }

    public async Task<Result> SaveCheckedAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure(ConcurrencyErrors.PreconditionFailed);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            // DECISION (review 1 #1): two parallel CreateTask calls can reserve the same number; when SQL Server runs the INSERT
            // before the conditional Project UPDATE, the loser fails on the (ProjectId, Number) unique index instead of the
            // token. It is the same race, so it is reported the same way and the append-only retry (then 409) handles it.
            return Result.Failure(ConcurrencyErrors.PreconditionFailed);
        }
    }

    // 2601: duplicate key in a unique index; 2627: unique constraint violation.
    private static bool IsUniqueViolation(DbUpdateException ex) =>
        ex.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 };

    public void DiscardChanges() => dbContext.ChangeTracker.Clear();

    private List<IDomainEvent> CollectDomainEvents() =>
        [.. TrackedAggregateRoots().SelectMany(entity => (IEnumerable<IDomainEvent>)DomainEventsProperties
            .GetOrAdd(entity.GetType(), type => type.GetProperty(nameof(AggregateRoot<Guid>.DomainEvents))!)
            .GetValue(entity)!)];

    private List<object> TrackedAggregateRoots() =>
        [.. dbContext.ChangeTracker.Entries()
            .Where(e => AggregateRootConvention.IsAggregateRoot(e.Metadata.ClrType))
            .Select(e => e.Entity)];
}
