using TaskPilot.Domain.Common.Ids;

namespace TaskPilot.Domain.Common.Messaging;

/// <summary>Asks the Worker for one attempt of a delivery (ADR 0164). It carries no URL, branch or credential.</summary>
public sealed record DeliverAgentRun(AgentDeliveryId DeliveryId, int Attempt);
