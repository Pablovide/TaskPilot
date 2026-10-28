namespace TaskPilot.Domain.Agents.Runs;

public enum AgentRunDeliveryAction
{
    Ignore,
    Start,
    InterruptThenStart,
    DeadLetter,
}
