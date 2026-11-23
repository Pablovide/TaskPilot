using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Identity.Users;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Tasks.Activity;

/// <summary>TaskAssigned to ActivityType.Assigned, data <c>{"v":1,"assignee":ref}</c>; the actor is <c>By</c> (ADR 0089).</summary>
public sealed class TaskAssignedActivityHandler(IActivityEntryRepository activity, IUserRepository users)
    : IDomainEventHandler<TaskAssigned>
{
    public async Task<Result> HandleAsync(TaskAssigned domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        var assignee = await ActivityActorRef.ResolveAsync(users, domainEvent.Assignee, cancellationToken);

        return await ActivityEntryWriter.AddAsync(
            activity, domainEvent.TaskItemId, domainEvent.By, ActivityType.Assigned,
            ActivityData.Assigned(assignee), domainEvent.OccurredAt, cancellationToken);
    }
}
