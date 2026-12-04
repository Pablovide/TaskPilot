using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Tasks.Commands;

/// <summary>
/// Every AssignTask path that involves the agent (C12, ADR 0126): the new assignee is the agent (hand-over, first assignment) or the
/// current assignee is the agent (back to a human). Declared in the Tasks module because Tasks may not reference Agents;
/// implemented by the agents module (<c>AgentHandoverService</c>). <c>TaskCommands.AssignAsync</c> keeps the human-only paths and
/// delegates the rest here.
/// </summary>
/// <remarks>
/// Contract of an implementation: resolve the task through the project access guard (404), check <c>If-Match</c> (412), validate
/// the request (400: instruction for a hand-over, context note, branch syntax), then the 409 pre-checks in the order of C13; apply
/// <c>Assign</c> (first assignment) + <c>Reassign</c> and <c>AgentRun.Queue(Pipeline, ...)</c> in one unit of work, publish the run
/// after commit. It never writes to Git. The instruction, the note and the task text are untrusted data for the agent.
/// </remarks>
public interface IAgentAssignment
{
    Task<Result<AssignTaskResult>> AssignAsync(
        TaskItemId taskId,
        long expectedVersion,
        AssignTaskInput input,
        CommandUser user,
        DateTimeOffset now,
        CancellationToken cancellationToken = default);
}
