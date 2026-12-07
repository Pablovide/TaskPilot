namespace TaskPilot.Domain.Agents.Runs;

public enum StageOutcome
{
    Pass = 0,
    Bounce = 1,
    Blocked = 2,

    /// <summary>
    /// The Planner or the Implementer needs more context from a human (C4): the stage is stored and the run escalates
    /// <see cref="EscalationKind.MissingContext"/> with <see cref="AgentRunReasons.MissingContext"/>. The question itself stays in the
    /// stage output (model output, data only).
    /// </summary>
    MissingContext = 3,
}
