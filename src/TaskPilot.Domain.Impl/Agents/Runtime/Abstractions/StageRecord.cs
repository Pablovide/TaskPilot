using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Agents.Runtime.Abstractions;

/// <summary>One stage execution to record (C7).</summary>
/// <param name="Stage">The stage that ran; must be the run's <c>NextStage</c>.</param>
/// <param name="OutputJson">The validated stage output as camelCase JSON of its stage record (C6); model output, stored as data.</param>
/// <param name="Outcome">The stage outcome (MissingContext only for Planner and Implementer).</param>
/// <param name="Findings">Reviewer findings; None unless a reviewer bounce.</param>
/// <param name="Usage">The stage's usage (all attempts), stored for reporting only.</param>
/// <param name="PromptTemplate">The versioned template id of the call, for example <c>planner.v1</c>.</param>
public sealed record StageRecord(
    PipelineStage Stage,
    string OutputJson,
    StageOutcome Outcome,
    ReviewFindingKinds Findings,
    TokenUsage Usage,
    string? PromptTemplate);
