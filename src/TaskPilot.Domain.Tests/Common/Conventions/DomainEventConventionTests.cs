using TaskPilot.Domain.Common.Primitives;

namespace TaskPilot.Domain.Tests.Common.Conventions;

public class DomainEventConventionTests
{
    private static readonly string[] RequiredEvents =
    [
        "UserCreated", "TaskCreated", "TaskStatusChanged", "TaskReassigned", "TaskBlocked", "CommentAdded",
        "RefinementRoundEvaluated", "AgentRunStatusChanged",
    ];

    [Fact]
    public void EverySpecifiedEventExists()
    {
        var names = DomainAssembly.DomainEvents.Select(t => t.Name).ToList();

        Assert.All(RequiredEvents, required => Assert.Contains(required, names));
    }

    [Fact]
    public void EventsArePublicSealedRecords()
    {
        foreach (var type in DomainAssembly.DomainEvents)
        {
            Assert.True(type.IsPublic && type.IsSealed, type.Name);
            Assert.True(type.GetMethod("<Clone>$") is not null, $"{type.Name} must be a record.");
        }
    }

    [Fact]
    public void EventNamesArePastTense()
    {
        Assert.All(DomainAssembly.DomainEvents, t => Assert.EndsWith("ed", t.Name, StringComparison.Ordinal));
    }

    [Fact]
    public void EventsCarryOccurredAt()
    {
        foreach (var type in DomainAssembly.DomainEvents)
        {
            var property = type.GetProperty(nameof(IDomainEvent.OccurredAt));

            Assert.True(property?.PropertyType == typeof(DateTimeOffset), type.Name);
        }
    }

    [Fact]
    public void EventsCarryAtLeastOneId()
    {
        foreach (var type in DomainAssembly.DomainEvents)
        {
            var hasId = type.GetProperties()
                .Any(p => p.PropertyType.Namespace == "TaskPilot.Domain.Common.Ids");

            Assert.True(hasId, $"{type.Name} must carry an ID.");
        }
    }
}
