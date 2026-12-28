using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;

namespace TaskPilot.Domain.Agents.Deliveries;

/// <summary>
/// Raised when a delivery is created (<paramref name="From"/> null) and on every change of its status or failure code. A Pushed
/// delivery whose pull request failed, or that is retried, has the same From and To.
/// </summary>
public sealed record AgentDeliveryStatusChanged(
    AgentDeliveryId DeliveryId,
    AgentRunId RunId,
    TaskItemId TaskItemId,
    ProjectId ProjectId,
    AgentDeliveryStatus? From,
    AgentDeliveryStatus To,
    AgentDeliveryFailure? FailureCode,
    int Attempt,
    DateTimeOffset OccurredAt) : IDomainEvent;
