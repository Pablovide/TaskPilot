using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Agents.Runtime.Abstractions;

/// <summary>
/// What the executor hands <see cref="IAgentRunEffects.ApplyAsync"/>: the run and its task, both freshly read and tracked by the
/// executor's unit of work after the handler's last model call.
/// </summary>
/// <param name="Run">The Running run (fresh read; the effects only read it, the executor applies <c>Succeed</c>). Pipeline stages are
/// never recorded here: 3.8 commits each stage through a side scope as it runs (ADR 0115 amendment, review 2 R2-01).</param>
/// <param name="Task">The run's task (fresh read, tracked); its state may differ from the one the handler saw at start.</param>
/// <param name="Now">The time of this application, from the run clock (the effects never read a clock themselves).</param>
public sealed record AgentRunApplyContext(AgentRun Run, TaskItem Task, DateTimeOffset Now);
