using System.ComponentModel.DataAnnotations;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Domain.Agents.Runs;

namespace TaskPilot.Api.Contracts.Agents;

/// <summary>The agent run resource (AgentRun aggregate). Read-only; changes happen through commands.</summary>
public sealed record AgentRunResponse(
    Guid Id,
    Guid TaskId,
    AgentRunKind Kind,
    AgentRunStatus Status,
    DateTimeOffset QueuedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? FinishedAt,
    [property: StringLength(2000)] string? Reason,
    EscalationKind? EscalationKind,
    [property: Range(0, int.MaxValue)] int Attempt,
    [property: Range(1, int.MaxValue)] int TokenBudget,
    TokenUsageDto TokenUsage,
    RunLimitsDto Limits,
    PipelineProfile? Profile,
    [property: Range(0, int.MaxValue)] int ReviewCycles,
    [property: Range(0, int.MaxValue)] int TestCycles,
    [property: Range(0, int.MaxValue)] int TotalStageExecutions,
    PipelineStage? NextStage,
    [property: StringLength(40, MinimumLength = 40)] string? BaseCommit,
    [property: StringLength(255)] string? Branch,
    IReadOnlyList<AgentRunStageDto> Stages,
    bool HasProposal,
    [property: StringLength(200)] string? Model,
    [property: StringLength(100)] string? PromptTemplate,
    DateTimeOffset? CancellationRequestedAt,
    DateTimeOffset? LastHeartbeatAt,
    AgentRunTrigger Trigger,
    Guid? RetryOf,
    [property: StringLength(500)] string? FailureDetail,
    AgentRunDeliveryDto? Delivery);
