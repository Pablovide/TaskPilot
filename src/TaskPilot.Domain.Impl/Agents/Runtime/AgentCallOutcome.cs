namespace TaskPilot.Domain.Agents.Runtime;

/// <summary>The outcome class of one provider attempt, logged at Information (R6). It never carries model text.</summary>
public enum AgentCallOutcome
{
    Success = 0,
    InvalidOutput = 1,
    ValidationFailed = 2,
    ProviderUnavailable = 3,
    RateLimited = 4,
    ModelNotAvailable = 5,
    ContextTooLarge = 6,
    ProviderCannotRun = 7,
    TokenBudgetExceeded = 8,
    ProviderTimeout = 9,
}
