using TaskPilot.Domain.Common.Ids;

namespace TaskPilot.Domain.Common.Messaging;

public interface IAgentRunDispatcher
{
    Task DispatchAsync(AgentRunId agentRunId, int attempt, CancellationToken cancellationToken = default);
}
