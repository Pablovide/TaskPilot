using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Tasks.Queries;

namespace TaskPilot.Domain.Tasks.Commands;

/// <summary>
/// The result of AssignTask (C12): the task after the command and, when the command queued a pipeline run (a hand-over or a first
/// assignment to the agent), that run. <see cref="Run"/> set means 202 Accepted with the run; null means 200 with the task.
/// </summary>
/// <remarks>
/// DECISION (WS0): C12 names the run part <c>AgentRunReadModel</c>; the domain has no such read model (AgentRunQueries returns the
/// aggregate and the Api maps it to <c>AgentRunResponse</c>), so the run is the <see cref="AgentRun"/> aggregate as committed.
/// </remarks>
public sealed record AssignTaskResult(TaskDetailReadModel Task, AgentRun? Run);
