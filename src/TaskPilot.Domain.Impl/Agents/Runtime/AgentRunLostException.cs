namespace TaskPilot.Domain.Agents.Runtime;

/// <summary>
/// The run row no longer belongs to this execution (the sweeper interrupted it, or another delivery restarted it). The
/// executor stops without writing and the delivery is acknowledged; the new owner finishes the run.
/// </summary>
internal sealed class AgentRunLostException : Exception
{
    public AgentRunLostException()
        : base("The run is no longer owned by this execution.")
    {
    }

    public AgentRunLostException(string message)
        : base(message)
    {
    }

    public AgentRunLostException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
