using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Agents.Runtime.Abstractions;

/// <summary>
/// What the executor hands a handler for one attempt (C8). <see cref="Run"/> and <see cref="Task"/> are the executor's reads at
/// start; the handler reads them (and may record its template on the run) but never saves and never stages: its writes are
/// returned as effects and applied on fresh reads after the call (see <see cref="IAgentRunHandler"/>).
/// </summary>
/// <param name="Run">The Running run (attempt already incremented and committed).</param>
/// <param name="Task">The run's task, loaded by the executor; the handler re-checks its own preconditions (R7).</param>
/// <param name="ProjectId">The task's project, for repository context and access-free reads.</param>
/// <param name="Provider">The provider configuration the run uses; never put its secret into a prompt.</param>
/// <param name="Calls">The structured-call helper bound to this run and to the provider's <c>ILlmClient</c>.</param>
/// <param name="Prompts">The prompt builder (templates, sections, token budgets).</param>
/// <param name="Clock">The run clock (fake in tests); every <c>now</c> the handler passes comes from it.</param>
public sealed record AgentRunContext(
    AgentRun Run,
    TaskItem Task,
    ProjectId ProjectId,
    AiProviderConfig Provider,
    IStructuredCallHelper Calls,
    IPromptBuilder Prompts,
    TimeProvider Clock);
