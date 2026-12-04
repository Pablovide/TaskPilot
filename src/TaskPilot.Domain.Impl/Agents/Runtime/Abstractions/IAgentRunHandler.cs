using TaskPilot.Domain.Agents.Runs;

namespace TaskPilot.Domain.Agents.Runtime.Abstractions;

/// <summary>
/// Executes one kind of agent run inside the generic executor (R2, ADR 0115). The executor resolves exactly one handler per
/// <see cref="AgentRunKind"/>: <c>AnalystRunHandler</c> in 3.6; 3.8 registers a <c>PipelineRunHandler</c> for
/// <see cref="AgentRunKind.Pipeline"/> without changing this interface (until then a Pipeline run fails with
/// <see cref="AgentRunReasons.PipelineNotAvailable"/>).
/// </summary>
/// <remarks>
/// <para>Contract with the executor:</para>
/// <list type="bullet">
/// <item>The run is already <see cref="AgentRunStatus.Running"/> and that state is committed before the handler is called.</item>
/// <item>The handler never changes the run's status (no Succeed / Fail / Escalate / Cancel) and never calls
/// <c>IUnitOfWork.SaveChangesAsync</c>: it returns an <see cref="AgentRunOutcome"/> and the executor applies it.</item>
/// <item>Business effects (rounds, agent comments, the task promotion, pipeline stages) are never staged in the shared unit of
/// work: the handler returns them as <see cref="AgentRunOutcome.Effects"/> (<see cref="IAgentRunEffects"/>) with its validated
/// output in memory. After the last model call the executor discards its unit of work, re-reads the run and the task, applies the
/// effects on those fresh instances and commits them with the terminal transition in one unit of work (R8), re-applying them on a
/// concurrency conflict without calling the model again (3.6 review 1 R1-01). A non-success outcome writes nothing but the
/// transition. The helper commits each attempt's usage on the run row only, in a scope of its own (C8, R1-04).</item>
/// <item>The token is linked to the host stop token, the run timeout and the cancellation watcher; an
/// <see cref="OperationCanceledException"/> propagates and the executor decides Cancelled, timed out or interrupted.</item>
/// <item>Task text, comments and repository content are untrusted data: they only enter a prompt as untrusted
/// <see cref="PromptSection"/>s, never as instructions, and are never logged above Debug.</item>
/// </list>
/// </remarks>
public interface IAgentRunHandler
{
    AgentRunKind Kind { get; }

    Task<AgentRunOutcome> ExecuteAsync(AgentRunContext context, CancellationToken cancellationToken);
}
