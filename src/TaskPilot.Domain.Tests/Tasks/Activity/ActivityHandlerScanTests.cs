using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Tasks.Activity;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Tests.Tasks.Activity;

/// <summary>A4: the twelve events have exactly one handler each in Domain.Impl; the agent types have none (3.6/3.7).</summary>
public class ActivityHandlerScanTests
{
    private static readonly Type[] ActivityEvents =
    [
        typeof(TaskCreated), typeof(TaskStatusChanged), typeof(TaskAssigned), typeof(TaskReassigned), typeof(TaskBlocked),
        typeof(TaskUnblocked), typeof(CommentAdded), typeof(CommentEdited), typeof(TaskDetailsEdited), typeof(AttachmentAdded),
        typeof(TaskLinkAdded), typeof(TaskLinkRemoved),
    ];

    private static List<(Type Handler, Type Event)> Handlers() =>
        [.. typeof(TaskCreatedActivityHandler).Assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false })
            .SelectMany(t => t.GetInterfaces()
                .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IDomainEventHandler<>))
                .Select(i => (Handler: t, Event: i.GetGenericArguments()[0])))];

    [Fact]
    public void EveryActivityEventHasExactlyOneHandler()
    {
        var handlers = Handlers();

        foreach (var eventType in ActivityEvents)
        {
            var found = Assert.Single(handlers, h => h.Event == eventType);
            Assert.Equal($"{eventType.Name}ActivityHandler", found.Handler.Name);
            Assert.Equal(typeof(TaskCreatedActivityHandler).Namespace, found.Handler.Namespace);
        }
    }

    [Fact]
    public void ActivityHandlersExistOnlyForTheTwelveEvents()
    {
        var inActivityNamespace = Handlers().Where(h => h.Handler.Namespace == typeof(TaskCreatedActivityHandler).Namespace);

        Assert.Equal(
            ActivityEvents.Select(e => e.FullName).Order(StringComparer.Ordinal),
            inActivityNamespace.Select(h => h.Event.FullName).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void NoHandlerExistsForAgentActivityTypes()
    {
        // The agent types 7-9 are reserved for 3.6/3.7: no handler may write them yet.
        var writers = typeof(TaskCreatedActivityHandler).Assembly.GetTypes()
            .Where(t => t.Namespace == typeof(TaskCreatedActivityHandler).Namespace)
            .Select(t => t.Name);

        Assert.DoesNotContain(writers, n => n.Contains("Refinement", StringComparison.Ordinal) || n.Contains("AgentRun", StringComparison.Ordinal));
        Assert.DoesNotContain(Handlers(), h => h.Event.Namespace!.StartsWith("TaskPilot.Domain.Agents", StringComparison.Ordinal));
    }

    [Fact]
    public void EachHandlerImplementsExactlyOneHandlerInterface()
    {
        foreach (var group in Handlers().GroupBy(h => h.Handler).Where(g => g.Key.Namespace == typeof(TaskCreatedActivityHandler).Namespace))
        {
            Assert.Single(group);
        }
    }
}
