using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Agents.Choreography;

/// <summary>Shared steps of the choreography handlers (C16): filter, load, record a business failure.</summary>
internal static class PipelineRunEvents
{
    /// <summary>A Pipeline run entering <paramref name="to"/>; analyst runs are never choreographed (their effects are theirs).</summary>
    public static bool Is(AgentRunStatusChanged domainEvent, AgentRunStatus to) =>
        domainEvent.Kind == AgentRunKind.Pipeline && domainEvent.To == to;

    /// <summary>The task of the event (tracked: the same unit of work saves it), or null when it is gone.</summary>
    public static Task<TaskItem?> TaskAsync(ITaskItemRepository tasks, AgentRunStatusChanged domainEvent, CancellationToken ct) =>
        tasks.GetByIdAsync(domainEvent.TaskItemId, ct);

    /// <summary>
    /// A follow-up that did not apply for a business reason: Warning with the fixed event name and the error code, the follow-up
    /// note for the AgentRunFinished entry, and a success result so nothing is rolled back (P5).
    /// </summary>
    public static Result NotApplied(
        IAgentRunLog log, PipelineFollowUps followUps, AgentRunStatusChanged domainEvent, string eventName, DomainError error)
    {
        log.Warning(eventName, domainEvent.RunId, error.Code);
        followUps.NotApplied(domainEvent.RunId, error);
        return Result.Success();
    }

    /// <summary>The task was moved by someone else before (C16 rows 1 and 2): a silent no-op.</summary>
    public static bool AlreadyMoved(Result result) => result.IsFailure && result.Error == TaskErrors.InvalidTransition;
}
