namespace TaskPilot.Infrastructure.Health;

// DECISION: Infrastructure has no ASP.NET Core framework reference and package additions are lead-owned.
// These dependency probes stay framework-neutral; host registration adapts them to IHealthCheck.
