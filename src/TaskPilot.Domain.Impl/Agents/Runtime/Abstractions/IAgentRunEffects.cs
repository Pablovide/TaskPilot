namespace TaskPilot.Domain.Agents.Runtime.Abstractions;

/// <summary>
/// The business effects of a successful run, kept in memory after the handler's last model call and applied by the executor on
/// FRESH tracked state (3.6 review 1 R1-01, ADR 0115/0116): the executor discards its unit of work, re-reads the run and the task
/// tracked, calls <see cref="ApplyAsync"/>, then commits the effects with <c>Succeed</c>. On a concurrency conflict at that
/// commit (a human wrote to the task meanwhile) it discards everything and calls <see cref="ApplyAsync"/> again on newer state,
/// a bounded number of times; the model is never called again for the same execution.
/// </summary>
/// <remarks>
/// <para>Rules for an implementation:</para>
/// <list type="bullet">
/// <item>Idempotent with respect to fresh state: every call starts from a clean unit of work, so it re-reads whatever else it
/// needs (tracked) through its repositories and stages its changes on those instances only. It never keeps tracked instances
/// between calls and never saves.</item>
/// <item>It re-checks the business rules that a concurrent write may have broken and returns a non-success outcome (for
/// example <c>Failed(AgentRunReasons.ProjectArchived)</c>) when nothing must be written; the executor then discards the staged
/// changes and commits only that terminal transition.</item>
/// <item>No model call, no cancellation token from the run: the output is already validated and the usage committed.</item>
/// </list>
/// </remarks>
public interface IAgentRunEffects
{
    Task<AgentRunOutcome> ApplyAsync(AgentRunApplyContext context, CancellationToken cancellationToken);
}
