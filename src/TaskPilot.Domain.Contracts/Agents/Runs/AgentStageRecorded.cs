using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Agents.Runs;

/// <summary>
/// Raised by <see cref="AgentRun.RecordStage"/> for every stored stage execution (C6), before any escalation the outcome causes; the
/// source of the <c>AgentStageCompleted</c> activity entry (C14). <see cref="Usage"/> is the stage's own usage, <see cref="Model"/> the
/// run's last model (null before any call reported one). DECISION: C6 names the time <c>At</c>; it is <c>OccurredAt</c> because
/// every <see cref="IDomainEvent"/> carries it under that name.
/// </summary>
public sealed record AgentStageRecorded(
    AgentRunId RunId,
    TaskItemId TaskItemId,
    PipelineStage Stage,
    int Cycle,
    StageOutcome Outcome,
    ReviewFindingKinds Findings,
    TokenUsage Usage,
    string? PromptTemplate,
    string? Model,
    DateTimeOffset OccurredAt) : IDomainEvent;
