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
/// <item>Business effects (rounds, agent comments, the task promotion) are staged through the repositories only after the
/// handler's last model call; the executor commits them together with the terminal transition in one unit of work (R8). A
/// non-success outcome discards them. The helper commits only the run's usage after each attempt (C8), so effects staged
/// earlier would be committed too early.</item>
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
