using TaskPilot.Domain.Common.Ids;

namespace TaskPilot.Domain.Common.Messaging;

public sealed record RunAgentRun(AgentRunId AgentRunId, int Attempt);
