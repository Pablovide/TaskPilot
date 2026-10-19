using TaskPilot.Domain.Common.Primitives;

namespace TaskPilot.Domain.Tests.Common.Primitives;

public class AggregateRootTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void NewAggregateHasNoEvents()
    {
        Assert.Empty(new TestAggregate(1).DomainEvents);
    }

    [Fact]
    public void RaiseCollectsEventsInOrder()
    {
        var aggregate = new TestAggregate(1);
        var first = new TestEvent(Now);
        var second = new TestEvent(Now.AddMinutes(1));

        aggregate.DoSomething(first);
        aggregate.DoSomething(second);

        Assert.Equal(2, aggregate.DomainEvents.Count);
        Assert.Same(first, aggregate.DomainEvents[0]);
        Assert.Same(second, aggregate.DomainEvents[1]);
        Assert.Equal(Now, aggregate.DomainEvents[0].OccurredAt);
    }

    [Fact]
    public void ClearDomainEventsEmptiesCollection()
    {
        var aggregate = new TestAggregate(1);
        aggregate.DoSomething(new TestEvent(Now));

        aggregate.ClearDomainEvents();

        Assert.Empty(aggregate.DomainEvents);
    }

    [Fact]
    public void RaiseWithNullThrows()
    {
        Assert.Throws<ArgumentNullException>(() => new TestAggregate(1).DoSomething(null!));
    }

    [Fact]
    public void AggregateIsEntityWithIdEquality()
    {
        Assert.True(new TestAggregate(3) == new TestAggregate(3));
        Assert.True(new TestAggregate(3) != new TestAggregate(4));
    }

    [Fact]
    public void DomainEventsCannotBeMutatedThroughTheExposedList()
    {
        var aggregate = new TestAggregate(1);
        aggregate.DoSomething(new TestEvent(Now));

        Assert.False(aggregate.DomainEvents is List<IDomainEvent>);
    }
}
