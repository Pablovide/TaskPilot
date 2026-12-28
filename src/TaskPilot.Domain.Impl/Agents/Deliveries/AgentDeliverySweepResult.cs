namespace TaskPilot.Domain.Agents.Deliveries;

/// <summary>Counts of one sweep, logged by the Worker's hosted service.</summary>
public sealed record AgentDeliverySweepResult(int Found, int Restarted, int Stopped, int Skipped, int Errors);
