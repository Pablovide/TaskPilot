using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Identity.Users;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Tasks.Activity;

/// <summary>TaskUnassigned to ActivityType.Unassigned, data <c>{"v":1,"from":ref,"reason"}</c>; the actor is <c>By</c> (ADR 0161).</summary>
public sealed class TaskUnassignedActivityHandler(IActivityEntryRepository activity, IUserRepository users)
    : IDomainEventHandler<TaskUnassigned>
{
    public async Task<Result> HandleAsync(TaskUnassigned domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        var from = await ActivityActorRef.ResolveAsync(users, domainEvent.From, cancellationToken);

        return await ActivityEntryWriter.AddAsync(
            activity, domainEvent.TaskItemId, domainEvent.By, ActivityType.Unassigned,
            ActivityData.Unassigned(from, domainEvent.Reason), domainEvent.OccurredAt, cancellationToken);
    }
}
