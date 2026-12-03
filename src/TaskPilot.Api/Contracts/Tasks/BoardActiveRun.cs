using TaskPilot.Domain.Agents.Runs;

namespace TaskPilot.Api.Contracts.Tasks;

/// <summary>The Queued or Running agent run of the task (3.6 R11), null when there is none.</summary>
public sealed record BoardActiveRun(Guid Id, AgentRunKind Kind, AgentRunStatus Status);
