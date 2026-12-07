using System.Text.Json;
using TaskPilot.Domain.Agents.Llm.Schemas;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Agents.Runtime.Abstractions;

/// <summary>
/// What the executor hands a handler for one attempt (C8). <see cref="Run"/> and <see cref="Task"/> are the executor's reads at
/// start; the handler reads them (and may record its template on the run) but never saves and never stages: its writes are
/// returned as effects and applied on fresh reads after the call (see <see cref="IAgentRunHandler"/>). The one exception is
/// pipeline progress, committed through <see cref="Stages"/> (3.8, C7).
/// </summary>
/// <param name="Run">The Running run (attempt already incremented and committed).</param>
/// <param name="Task">The run's task, loaded by the executor; the handler re-checks its own preconditions (R7).</param>
/// <param name="ProjectId">The task's project, for repository context and access-free reads.</param>
/// <param name="Provider">The provider configuration the run uses; never put its secret into a prompt.</param>
/// <param name="Calls">The structured-call helper bound to this run and to the provider's <c>ILlmClient</c>.</param>
/// <param name="Prompts">The prompt builder (templates, sections, token budgets).</param>
/// <param name="Clock">The run clock (fake in tests); every <c>now</c> the handler passes comes from it.</param>
/// <param name="Stages">Commits pipeline stages and the base in a side scope (C7); the analyst never uses it.</param>
public sealed record AgentRunContext(
    AgentRun Run,
    TaskItem Task,
    ProjectId ProjectId,
    AiProviderConfig Provider,
    IStructuredCallHelper Calls,
    IPromptBuilder Prompts,
    TimeProvider Clock,
    IAgentRunStageRecorder Stages)
{
    /// <summary>
    /// Records one stage (P7 <c>RecordStageAsync</c>): serializes <paramref name="output"/> as camelCase JSON of its stage record
    /// (the strict model-output options, C6) and commits it through <see cref="Stages"/>.
    /// </summary>
    public Task<StageRecordResult> RecordStageAsync<TOutput>(
        PipelineStage stage,
        TOutput output,
        StageOutcome outcome,
        ReviewFindingKinds findings,
        TokenUsage usage,
        string? promptTemplate,
        CancellationToken cancellationToken)
        where TOutput : class
    {
        ArgumentNullException.ThrowIfNull(output);
        var json = JsonSerializer.Serialize(output, LlmJson.Options);
        return Stages.RecordAsync(new StageRecord(stage, json, outcome, findings, usage, promptTemplate), cancellationToken);
    }

    /// <summary>Records the run's base commit and working branch (C10) through <see cref="Stages"/>.</summary>
    public Task<StageRecordResult> RecordBaseAsync(string baseCommit, BranchName? branch, CancellationToken cancellationToken) =>
        Stages.RecordBaseAsync(baseCommit, branch, cancellationToken);
}
