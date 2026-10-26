using System.ComponentModel.DataAnnotations;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Domain.Agents.Runs;

namespace TaskPilot.Api.Contracts.Agents;

public sealed record StageExecutionDto(
    PipelineStage Stage,
    [property: Range(1, int.MaxValue)] int Cycle,
    string Output,
    StageOutcome Outcome,
    IReadOnlyList<ReviewFindingKind> Findings,
    TokenUsageDto TokenUsage,
    DateTimeOffset At);
