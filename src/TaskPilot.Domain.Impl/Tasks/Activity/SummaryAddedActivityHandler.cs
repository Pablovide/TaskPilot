using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Tasks.Activity;

/// <summary>
/// TaskSummaryAdded to ActivityType.SummaryAdded (P9, C14): data <c>{summaryId, outcome, authorKind, runId?}</c>, actor the summary's
/// author (the agent for a run summary, the human for a note). The body is never stored in the entry.
/// </summary>
public sealed class SummaryAddedActivityHandler(IActivityEntryRepository activity) : IDomainEventHandler<TaskSummaryAdded>
{
    public Task<Result> HandleAsync(TaskSummaryAdded domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        return ActivityEntryWriter.AddAsync(
            activity, domainEvent.TaskItemId, domainEvent.Author, ActivityType.SummaryAdded,
            ActivityData.SummaryAdded(domainEvent.SummaryId, domainEvent.Outcome, domainEvent.Author.Kind, domainEvent.RunId),
            domainEvent.OccurredAt, cancellationToken);
    }
}
