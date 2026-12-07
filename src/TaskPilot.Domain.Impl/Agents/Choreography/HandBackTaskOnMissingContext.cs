using TaskPilot.Domain.Agents.Memory;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Agents.Choreography;

/// <summary>
/// task-status.md row 4 (P5, C16): a Pipeline run escalates with MissingContext -> <c>EscalateForMissingContext(Agent)</c> (back to
/// Backlog) and <c>Reassign</c> to the human who made the last hand-over to the agent, actor the agent, branch kept, context note
/// <c>"&lt;summary headline&gt; Question: &lt;question&gt;"</c> truncated to the note limit. The question is model output: it reaches
/// the human as data in the note, never in a reason or a log.
/// </summary>
/// <remarks>
/// DECISION (P5): "missing context -> back to Backlog" and back to the delegator, so the question is visible to someone who can
/// answer it. When no human hand-over exists (not reachable through the API) the task still goes back to Backlog and the
/// reassignment is recorded as a follow-up <c>not-applied:Tasks.AssigneeRequired</c>.
/// </remarks>
public sealed class HandBackTaskOnMissingContext(
    ITaskItemRepository tasks, IAgentRunRepository runs, IAgentRunLog log, PipelineFollowUps followUps)
    : IDomainEventHandler<AgentRunStatusChanged>
{
    /// <summary>The longest context note the hand-back writes (the reassignment note column and the API limit).</summary>
    public const int ContextNoteMaxLength = 4000;

    public async Task<Result> HandleAsync(AgentRunStatusChanged domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (!PipelineRunEvents.Is(domainEvent, AgentRunStatus.Escalated)
            || domainEvent.EscalationKind != EscalationKind.MissingContext)
        {
            return Result.Success();
        }

        var task = await PipelineRunEvents.TaskAsync(tasks, domainEvent, cancellationToken);
        if (task is null)
        {
            return Result.Success();
        }

        var escalated = task.EscalateForMissingContext(Actor.Agent(), domainEvent.OccurredAt);
        if (escalated.IsFailure)
        {
            return PipelineRunEvents.NotApplied(log, followUps, domainEvent, ChoreographyEvents.HandBackNotApplied, escalated.Error);
        }

        await tasks.UpdateAsync(task, cancellationToken);

        var delegator = task.Reassignments.OrderBy(r => r.At).LastOrDefault(r => r.To.IsAgent && r.By.IsHuman)?.By;
        if (delegator is null)
        {
            return PipelineRunEvents.NotApplied(
                log, followUps, domainEvent, ChoreographyEvents.HandBackNotApplied, TaskErrors.AssigneeRequired);
        }

        if (task.Assignee == delegator)
        {
            return Result.Success();
        }

        var run = await runs.GetByIdAsync(domainEvent.RunId, cancellationToken);
        var reassigned = task.Reassign(delegator, Actor.Agent(), Note(run), instruction: null, branch: null, domainEvent.OccurredAt);
        if (reassigned.IsFailure)
        {
            return PipelineRunEvents.NotApplied(log, followUps, domainEvent, ChoreographyEvents.HandBackNotApplied, reassigned.Error);
        }

        return Result.Success();
    }

    /// <summary>The hand-back context note (C16): the run summary headline and the model's question, one line, capped.</summary>
    public static string Note(AgentRun? run)
    {
        var headline = run is null ? "Pipeline run escalated (MissingContext)." : TaskSummaryComposer.HeadlineOf(run);
        var question = run is null ? null : StageOutputReader.MissingContextQuestion(run);
        var note = $"{headline} Question: {TaskSummaryComposer.Plain(question ?? AgentRunReasons.MissingContext, ContextNoteMaxLength)}";
        return note.Length <= ContextNoteMaxLength ? note : note[..(ContextNoteMaxLength - 3)] + "...";
    }
}
