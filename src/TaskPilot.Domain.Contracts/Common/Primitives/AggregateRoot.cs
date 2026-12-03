namespace TaskPilot.Domain.Common.Primitives;

public abstract class AggregateRoot<TId> : Entity<TId>
    where TId : notnull
{
    private readonly List<IDomainEvent> _domainEvents = [];

    protected AggregateRoot(TId id)
        : base(id)
    {
    }

    protected AggregateRoot()
    {
    }

    public IReadOnlyList<IDomainEvent> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    protected void Raise(IDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        _domainEvents.Add(domainEvent);
    }

    /// <summary>
    /// Replaces a still pending event with an amended copy (same position), so one fact is dispatched once with everything that
    /// became known before the save. Throws when <paramref name="pending"/> is not pending on this aggregate.
    /// </summary>
    protected void ReplacePendingEvent(IDomainEvent pending, IDomainEvent replacement)
    {
        ArgumentNullException.ThrowIfNull(pending);
        ArgumentNullException.ThrowIfNull(replacement);
        var index = _domainEvents.FindIndex(e => ReferenceEquals(e, pending));
        if (index < 0)
        {
            throw new InvalidOperationException("The event is not pending on this aggregate.");
        }

        _domainEvents[index] = replacement;
    }
}
