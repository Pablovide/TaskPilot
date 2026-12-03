using TaskPilot.Domain.Common.Ids;

namespace TaskPilot.Domain.Agents.Analyst;

/// <summary>The default <see cref="IAnalystRunDiagnostics"/>: reports nothing. The Worker replaces it with a logging one.</summary>
public sealed class NullAnalystRunDiagnostics : IAnalystRunDiagnostics
{
    public void RepositoryContextUnavailable(AgentRunId runId, string errorCode)
    {
    }
}
