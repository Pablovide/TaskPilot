using TaskPilot.Domain.Agents.Deliveries;

namespace TaskPilot.Api.Contracts.Agents;

public static class AgentDeliveryMappings
{
    /// <summary>The commit id is saved before the push (C4), so it is shown only once the push is recorded.</summary>
    public static AgentRunDeliveryDto ToDto(this AgentDelivery delivery) => new(
        delivery.Status, delivery.Branch.Value, delivery.TargetBranch.Value,
        delivery.PushedAt is null ? null : delivery.CommitSha?.Value,
        delivery.PullRequestNumber, delivery.PullRequestUrl, delivery.FailureCode, delivery.UpdatedAt);
}
