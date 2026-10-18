using TaskPilot.Domain.Common.Primitives;

namespace TaskPilot.Domain.Tests.Common.Primitives;

internal sealed class TestAggregate : AggregateRoot<TestId>
{
    public TestAggregate(int id)
        : base(new TestId(id))
    {
    }

    public void DoSomething(IDomainEvent domainEvent) => Raise(domainEvent);
}
