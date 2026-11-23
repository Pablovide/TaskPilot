using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Identity.Users;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Tasks.Activity;

/// <summary>
/// TaskReassigned to ActivityType.Reassigned, data <c>{"v":1,"from":ref,"to":ref}</c>; the actor is <c>By</c>. The instructions
/// and context notes of the reassignment are never stored (ADR 0089).
/// </summary>
public sealed class TaskReassignedActivityHandler(IActivityEntryRepository activity, IUserRepository users)
    : IDomainEventHandler<TaskReassigned>
{
    public async Task<Result> HandleAsync(TaskReassigned domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        var from = await ActivityActorRef.ResolveAsync(users, domainEvent.From, cancellationToken);
        var to = await ActivityActorRef.ResolveAsync(users, domainEvent.To, cancellationToken);

        return await ActivityEntryWriter.AddAsync(
            activity, domainEvent.TaskItemId, domainEvent.By, ActivityType.Reassigned,
            ActivityData.Reassigned(from, to), domainEvent.OccurredAt, cancellationToken);
    }
}
