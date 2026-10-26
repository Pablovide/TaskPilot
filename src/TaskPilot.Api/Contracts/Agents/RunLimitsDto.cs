using System.ComponentModel.DataAnnotations;

namespace TaskPilot.Api.Contracts.Agents;

public sealed record RunLimitsDto(
    [property: Range(1, int.MaxValue)] int MaxReviewCycles,
    [property: Range(1, int.MaxValue)] int MaxTestCycles,
    [property: Range(1, int.MaxValue)] int MaxStageExecutions,
    [property: Range(1, int.MaxValue)] int MaxAttempts);
