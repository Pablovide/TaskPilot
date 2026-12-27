using System.ComponentModel.DataAnnotations;
using TaskPilot.Domain.Agents.Deliveries;

namespace TaskPilot.Api.Contracts.Agents;

/// <summary>Where the commit and the pull request of a run stand (ADR 0164). <see cref="CommitSha"/> is null until it was pushed.</summary>
public sealed record AgentRunDeliveryDto(
    AgentDeliveryStatus Status,
    [property: StringLength(255)] string Branch,
    [property: StringLength(255)] string TargetBranch,
    [property: StringLength(40, MinimumLength = 40)] string? CommitSha,
    [property: Range(1, int.MaxValue)] int? PullRequestNumber,
    Uri? PullRequestUrl,
    AgentDeliveryFailure? FailureCode,
    DateTimeOffset UpdatedAt);
