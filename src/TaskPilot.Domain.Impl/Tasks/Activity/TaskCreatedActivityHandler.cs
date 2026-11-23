using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Tasks.Activity;

/// <summary>TaskCreated to ActivityType.TaskCreated, data <c>{"v":1,"key":"TP-42"}</c> (ADR 0089).</summary>
public sealed class TaskCreatedActivityHandler(IActivityEntryRepository activity, IProjectRepository projects)
    : IDomainEventHandler<TaskCreated>
{
    public async Task<Result> HandleAsync(TaskCreated domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        // DECISION: without the project the key cannot be built and the schema requires it, so the handler returns a failed
        // Result (logged and ignored) instead of writing a malformed entry. Cannot happen today: the project exists.
        var key = await ActivityEntryWriter.ResolveKeyAsync(projects, domainEvent.ProjectId, domainEvent.Number, cancellationToken);
        if (key is null)
        {
            return Result.Failure(TaskErrors.NotFound);
        }

        return await ActivityEntryWriter.AddAsync(
            activity, domainEvent.TaskItemId, domainEvent.Reporter, ActivityType.TaskCreated,
            ActivityData.TaskCreated(key), domainEvent.OccurredAt, cancellationToken);
    }
}
