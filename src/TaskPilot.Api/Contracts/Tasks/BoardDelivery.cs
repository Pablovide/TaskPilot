using System.ComponentModel.DataAnnotations;
using TaskPilot.Domain.Agents.Deliveries;

namespace TaskPilot.Api.Contracts.Tasks;

/// <summary>The last delivery of the task for the pull request chip (ADR 0164), null when there is none.</summary>
public sealed record BoardDelivery(
    AgentDeliveryStatus Status,
    [property: Range(1, int.MaxValue)] int? PullRequestNumber,
    Uri? PullRequestUrl);
