using System.Linq.Expressions;

namespace TaskPilot.Domain.Agents.Deliveries;

/// <summary>
/// The stale-delivery predicate of <see cref="IAgentDeliveryRepository.GetStaleAsync"/> (C7), kept in the domain so the repository
/// translates the rule of <see cref="AgentDelivery.IsStale"/>: open, and not changed since <c>changedBefore</c>.
/// </summary>
public static class AgentDeliveryStaleness
{
    public static Expression<Func<AgentDelivery, bool>> Predicate(DateTimeOffset changedBefore) =>
        delivery => delivery.FailureCode == null
            && (delivery.Status == AgentDeliveryStatus.Pending || delivery.Status == AgentDeliveryStatus.Pushed)
            && delivery.UpdatedAt < changedBefore;
}
