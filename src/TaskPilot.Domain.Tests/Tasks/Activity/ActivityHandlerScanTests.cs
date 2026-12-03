using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Tasks.Activity;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Tests.Tasks.Activity;

/// <summary>A4: the twelve events have exactly one handler each in Domain.Impl; 3.6 adds the agent events one by one.</summary>
public class ActivityHandlerScanTests
{
    private static readonly Type[] ActivityEvents =
    [
        typeof(TaskCreated), typeof(TaskStatusChanged), typeof(TaskAssigned), typeof(TaskReassigned), typeof(TaskBlocked),
        typeof(TaskUnblocked), typeof(CommentAdded), typeof(CommentEdited), typeof(TaskDetailsEdited), typeof(AttachmentAdded),
        typeof(TaskLinkAdded), typeof(TaskLinkRemoved),
    ];

    // 3.6 (WS2, C16): the RefinementEvaluated type is written from RefinementRoundEvaluated by a handler named after the type.
    private static readonly (Type Event, string Handler)[] AgentActivityEvents =
    [
        (typeof(RefinementRoundEvaluated), nameof(RefinementEvaluatedActivityHandler)),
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
            ActivityEvents.Concat(AgentActivityEvents.Select(a => a.Event)).Select(e => e.FullName).Order(StringComparer.Ordinal),
            inActivityNamespace.Select(h => h.Event.FullName).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void EachAgentActivityEventHasItsNamedHandler()
    {
        var handlers = Handlers();

        foreach (var (eventType, handler) in AgentActivityEvents)
        {
            Assert.Equal(handler, Assert.Single(handlers, h => h.Event == eventType).Handler.Name);
        }

        // Only the listed agent events are handled so far; the run entries (AgentRun*) arrive with the runtime (WS1).
        Assert.DoesNotContain(
            Handlers(),
            h => h.Event.Namespace!.StartsWith("TaskPilot.Domain.Agents", StringComparison.Ordinal)
                && h.Handler.Namespace == typeof(TaskCreatedActivityHandler).Namespace
                && !AgentActivityEvents.Any(a => a.Event == h.Event));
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
