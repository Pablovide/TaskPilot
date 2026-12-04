using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tasks.Activity;

/// <summary>
/// AgentStageRecorded to ActivityType.AgentStageCompleted (P9, C14): one entry per recorded pipeline stage, actor the agent, the
/// entry's <c>Model</c> (the run's last model) and <c>TokenUsage</c> (the stage's own usage) set, data
/// <c>{runId, stage, cycle, outcome, findings[], tokens, promptTemplate?}</c>. The stage output is never stored here.
/// </summary>
/// <remarks>
/// DECISION: no estimated cost on a stage entry: the AgentRunFinished entry carries the run's cost, and a per-stage cost would be
/// counted twice by anyone summing the timeline. Rejected: pricing every stage.
/// </remarks>
public sealed class AgentStageCompletedActivityHandler(IActivityEntryRepository activity) : IDomainEventHandler<AgentStageRecorded>
{
    public async Task<Result> HandleAsync(AgentStageRecorded domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        var data = AgentRunActivityData.StageCompleted(
            domainEvent.RunId, domainEvent.Stage, domainEvent.Cycle, domainEvent.Outcome, domainEvent.Findings, domainEvent.Usage,
            domainEvent.PromptTemplate);
        var created = ActivityEntry.Create(
            domainEvent.TaskItemId,
            Actor.Agent(),
            ActivityType.AgentStageCompleted,
            data,
            domainEvent.Usage,
            string.IsNullOrWhiteSpace(domainEvent.Model) ? null : domainEvent.Model,
            null,
            domainEvent.OccurredAt);
        if (created.IsFailure)
        {
            return Result.Failure(created.Error);
        }

        await activity.AddAsync(created.Value, cancellationToken);
        return Result.Success();
    }
}
