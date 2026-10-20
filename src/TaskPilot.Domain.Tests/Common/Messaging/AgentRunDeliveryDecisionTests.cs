using TaskPilot.Domain.Agents.Runs;

namespace TaskPilot.Domain.Tests.Common.Messaging;

public sealed class AgentRunDeliveryDecisionTests
{
    [Theory]
    [InlineData(AgentRunStatus.Queued, 0, 3, AgentRunDeliveryAction.Start)]
    [InlineData(AgentRunStatus.Queued, 3, 3, AgentRunDeliveryAction.DeadLetter)]
    [InlineData(AgentRunStatus.Running, 1, 3, AgentRunDeliveryAction.InterruptThenStart)]
    [InlineData(AgentRunStatus.Running, 3, 3, AgentRunDeliveryAction.DeadLetter)]
    [InlineData(AgentRunStatus.Succeeded, 1, 3, AgentRunDeliveryAction.Ignore)]
    [InlineData(AgentRunStatus.Failed, 1, 3, AgentRunDeliveryAction.Ignore)]
    [InlineData(AgentRunStatus.Escalated, 1, 3, AgentRunDeliveryAction.Ignore)]
    [InlineData(AgentRunStatus.Cancelled, 1, 3, AgentRunDeliveryAction.Ignore)]
    public void DecideMapsStatusAndAttemptToAction(AgentRunStatus status, int attempt, int maxAttempts, AgentRunDeliveryAction expected)
    {
        Assert.Equal(expected, AgentRunDeliveryDecision.Decide(status, attempt, maxAttempts));
    }

    [Theory]
    [InlineData(-1, 3)]
    [InlineData(0, 0)]
    public void DecideDeadLettersInvalidLimits(int attempt, int maxAttempts)
    {
        Assert.Equal(AgentRunDeliveryAction.DeadLetter, AgentRunDeliveryDecision.Decide(AgentRunStatus.Queued, attempt, maxAttempts));
    }
}
