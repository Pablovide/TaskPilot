namespace TaskPilot.Domain.Agents.Runtime;

/// <summary>Counts of one sweep, logged by the Worker's hosted service.</summary>
public sealed record AgentRunSweepResult(int Found, int Republished, int Requeued, int Cancelled, int Failed, int Skipped, int Errors);
