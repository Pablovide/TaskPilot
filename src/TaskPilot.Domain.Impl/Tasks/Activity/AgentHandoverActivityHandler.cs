using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Identity.Users;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Tasks.Activity;

/// <summary>
/// A hand-over from a human to the agent to ActivityType.AgentHandover (P9, C14): data
/// <c>{runId, from: ref, to: ref, instruction (&lt;= 140 chars, ellipsis), branch}</c>, actor the human who handed over. It is
/// the ONLY entry of that reassignment: <see cref="TaskReassignedActivityHandler"/> skips human -> agent.
/// </summary>
/// <remarks>
/// DECISION: the source is the Pipeline <see cref="AgentRunQueued"/> of the hand-over's unit of work, not <c>TaskReassigned</c>
/// (C14 names the latter "with the run id from the active run"): the run is only Added in that unit of work, so a query for the
/// task's active run cannot see it yet, while the queued event carries its id. The reassignment is the task's last one (tracked,
/// same unit of work). A retry also queues a Pipeline run; it is skipped here (AgentRunRetried).
/// </remarks>
public sealed class AgentHandoverActivityHandler(IActivityEntryRepository activity, ITaskItemRepository tasks, IUserRepository users)
    : IDomainEventHandler<AgentRunQueued>
{
    public async Task<Result> HandleAsync(AgentRunQueued domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (domainEvent.Kind != AgentRunKind.Pipeline || domainEvent.Trigger == AgentRunTrigger.Retry)
        {
            return Result.Success();
        }

        var task = await tasks.GetByIdAsync(domainEvent.TaskItemId, cancellationToken);
        var handover = task is { Reassignments.Count: > 0 } ? task.Reassignments[^1] : null;
        if (handover is null || !handover.From.IsHuman || !handover.To.IsAgent)
        {
            return Result.Success();
        }

        var from = await ActivityActorRef.ResolveAsync(users, handover.From, cancellationToken);
        var to = await ActivityActorRef.ResolveAsync(users, handover.To, cancellationToken);

        return await ActivityEntryWriter.AddAsync(
            activity, domainEvent.TaskItemId, handover.By, ActivityType.AgentHandover,
            ActivityData.AgentHandover(domainEvent.RunId, from, to, handover.Instruction, handover.Branch.Value),
            handover.At, cancellationToken);
    }
}
