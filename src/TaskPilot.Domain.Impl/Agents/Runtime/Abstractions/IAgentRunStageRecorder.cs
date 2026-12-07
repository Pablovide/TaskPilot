using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Agents.Runtime.Abstractions;

/// <summary>
/// Commits pipeline progress while a handler runs (P7, C7, ADR 0126). Each call reads the run fresh in a side scope, applies the
/// domain method and commits at once (same gate and lost-run rule as the per-attempt usage commit), so recorded stages, cycles,
/// escalations and the base survive a crash and the UI sees progress. The handler never saves the run itself; usage is not counted
/// again (C5: the call helper already added every attempt's usage). Implemented by the runtime (<c>AgentRunSession</c>).
/// </summary>
public interface IAgentRunStageRecorder
{
    /// <summary>
    /// <c>AgentRun.RecordStage(..., countUsage: false)</c> and commit. A domain refusal is returned as <c>Recorded = false</c> with
    /// the run's current state; an escalation the stage causes is already terminal when this returns.
    /// </summary>
    Task<StageRecordResult> RecordAsync(StageRecord record, CancellationToken cancellationToken);

    /// <summary>
    /// <c>AgentRun.RecordBase(baseCommit, branch)</c> and commit (C10), before the planner call. The same values again (a resumed
    /// attempt) are a success; different ones are <c>Recorded = false</c>.
    /// </summary>
    Task<StageRecordResult> RecordBaseAsync(string baseCommit, BranchName? branch, CancellationToken cancellationToken);
}
