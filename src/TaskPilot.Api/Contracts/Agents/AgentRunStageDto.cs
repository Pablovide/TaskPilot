using System.ComponentModel.DataAnnotations;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Domain.Agents.Runs;

namespace TaskPilot.Api.Contracts.Agents;

/// <summary>One recorded pipeline stage (C20). <see cref="Detail"/> is set by GetAgentRun only, null in lists and run envelopes.</summary>
public sealed record AgentRunStageDto(
    PipelineStage Stage,
    [property: Range(1, int.MaxValue)] int Cycle,
    StageOutcome Outcome,
    IReadOnlyList<ReviewFindingKind> Findings,
    TokenUsageDto Tokens,
    DateTimeOffset At,
    [property: StringLength(100)] string? PromptTemplate,
    AgentRunStageDetailDto? Detail);
