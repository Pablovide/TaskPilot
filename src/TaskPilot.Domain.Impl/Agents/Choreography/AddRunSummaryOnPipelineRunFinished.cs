using TaskPilot.Domain.Agents.Memory;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Agents.Choreography;

/// <summary>
/// The per-run summary writer (P4, C15, ADR 0128): every terminal transition of a Pipeline run (executor, helper overrun, sweeper
/// interrupt limit, dead letter, API cancel of a Queued run) adds one <see cref="TaskSummary"/> to the task in the same unit of
/// work, author the agent, body from <see cref="TaskSummaryComposer"/>. Idempotent by run id; analyst runs add none (their rounds
/// and rationale are their memory).
/// </summary>
public sealed class AddRunSummaryOnPipelineRunFinished(ITaskItemRepository tasks, IAgentRunRepository runs, IAgentRunLog log)
    : IDomainEventHandler<AgentRunStatusChanged>
{
    public async Task<Result> HandleAsync(AgentRunStatusChanged domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (domainEvent.Kind != AgentRunKind.Pipeline || domainEvent.To is not (AgentRunStatus.Succeeded or AgentRunStatus.Failed
            or AgentRunStatus.Escalated or AgentRunStatus.Cancelled))
        {
            return Result.Success();
        }

        var task = await tasks.GetByIdAsync(domainEvent.TaskItemId, cancellationToken);
        var run = await runs.GetByIdAsync(domainEvent.RunId, cancellationToken);
        if (task is null || run is null || task.Summaries.Any(s => s.RunId == run.Id))
        {
            return Result.Success();
        }

        // R1-02: a fresh load does not keep insertion order, so the hand-over is chosen by time, not by position.
        var ordered = task.Reassignments.OrderBy(r => r.At).ToList();
        var handover = ordered.LastOrDefault(r => r.To.IsAgent && r.At <= run.QueuedAt)
            ?? ordered.LastOrDefault(r => r.To.IsAgent);
        var summary = TaskSummaryComposer.Compose(run, task, handover);
        var added = task.AddSummary(Actor.Agent(), summary.Body, summary.Outcome, domainEvent.OccurredAt, run.Id);
        if (added.IsFailure)
        {
            log.Warning(ChoreographyEvents.SummaryNotAdded, run.Id, added.Error.Code);
            return Result.Success();
        }

        await tasks.UpdateAsync(task, cancellationToken);
        return Result.Success();
    }
}
