namespace TaskPilot.Domain.Agents.Runs;

/// <summary>Why a run was handed to humans; stored on the run and carried by <see cref="AgentRunStatusChanged"/>.</summary>
public enum EscalationKind
{
    MissingContext = 0,
    Blocked = 1,
    ReviewLoopLimit = 2,
    TestLoopLimit = 3,
    StageLimit = 4,
    TokenBudget = 5,
}
