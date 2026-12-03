using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Tasks.Activity;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Tests.Tasks.Activity;

/// <summary>
/// A4: the twelve task events have exactly one handler each in Domain.Impl. 3.6 (R6, C16) adds the agent-run handlers:
/// AgentRunQueued has one, AgentRunStatusChanged two (Started and Finished, each ignoring the other transitions).
/// </summary>
public class ActivityHandlerScanTests
{
    private static readonly Type[] ActivityEvents =
    [
        typeof(TaskCreated), typeof(TaskStatusChanged), typeof(TaskAssigned), typeof(TaskReassigned), typeof(TaskBlocked),
        typeof(TaskUnblocked), typeof(CommentAdded), typeof(CommentEdited), typeof(TaskDetailsEdited), typeof(AttachmentAdded),
        typeof(TaskLinkAdded), typeof(TaskLinkRemoved),
    ];

    // 3.6 WS1: the agent-run handlers, by name and event. WS2 adds RefinementEvaluatedActivityHandler (RefinementRoundEvaluated).
    private static readonly (string Handler, Type Event)[] AgentRunHandlers =
    [
        ("AgentRunQueuedActivityHandler", typeof(TaskPilot.Domain.Agents.Runs.AgentRunQueued)),
        ("AgentRunStartedActivityHandler", typeof(TaskPilot.Domain.Agents.Runs.AgentRunStatusChanged)),
        ("AgentRunFinishedActivityHandler", typeof(TaskPilot.Domain.Agents.Runs.AgentRunStatusChanged)),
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
        var inActivityNamespace = Handlers().Where(h => h.Handler.Namespace == typeof(TaskCreatedActivityHandler).Namespace
            && !h.Event.Namespace!.StartsWith("TaskPilot.Domain.Agents", StringComparison.Ordinal));

        Assert.Equal(
            ActivityEvents.Select(e => e.FullName).Order(StringComparer.Ordinal),
            inActivityNamespace.Select(h => h.Event.FullName).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void AgentRunEventsHaveTheirActivityHandlers()
    {
        var agentHandlers = Handlers()
            .Where(h => h.Handler.Namespace == typeof(TaskCreatedActivityHandler).Namespace
                && h.Event.Namespace == typeof(TaskPilot.Domain.Agents.Runs.AgentRunQueued).Namespace)
            .Select(h => (h.Handler.Name, h.Event))
            .OrderBy(h => h.Name, StringComparer.Ordinal);

        Assert.Equal(AgentRunHandlers.OrderBy(h => h.Handler, StringComparer.Ordinal), agentHandlers);
    }

    [Fact]
    public void RefinementRoundEvaluatedHasItsActivityHandler()
    {
        var found = Assert.Single(Handlers(), h => h.Event == typeof(RefinementRoundEvaluated));

        Assert.Equal(nameof(RefinementEvaluatedActivityHandler), found.Handler.Name);
        Assert.Equal(typeof(TaskCreatedActivityHandler).Namespace, found.Handler.Namespace);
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
