using TaskPilot.Domain.Agents.Runs;

namespace TaskPilot.Domain.Agents.Deliveries;

/// <summary>The run and its delivery after a manual retry was accepted.</summary>
public sealed record RetriedDelivery(AgentRun Run, AgentDelivery Delivery);
