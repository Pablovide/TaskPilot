using TaskPilot.Domain.Agents.Runs;

namespace TaskPilot.Domain.Agents.Runtime.Abstractions;

/// <summary>
/// The run after a <see cref="IAgentRunStageRecorder"/> call (C7). The handler continues from it: Running with a
/// <see cref="NextStage"/> runs that stage, Running with none may succeed, any other status is already final (the executor's finish
/// step sees it).
/// </summary>
/// <param name="Recorded">False when the domain refused the call or the run was lost (nothing changed).</param>
/// <param name="Status">The run status after the commit.</param>
/// <param name="NextStage">The stage to run next; null when the pipeline completed or the run is no longer Running.</param>
/// <param name="ReviewCycles">Reviewer bounces so far.</param>
/// <param name="Escalation">The escalation kind when <see cref="Status"/> is Escalated.</param>
public sealed record StageRecordResult(
    bool Recorded,
    AgentRunStatus Status,
    PipelineStage? NextStage,
    int ReviewCycles,
    EscalationKind? Escalation);
