using TaskPilot.Domain.Common.Ids;

namespace TaskPilot.Domain.Agents.Analyst;

/// <summary>
/// Diagnostics the analyst reports to the host. The domain has no logging dependency (only the DI abstractions), so the Worker
/// implements this port with <c>ILogger</c>; the default registration is <see cref="NullAnalystRunDiagnostics"/>.
/// </summary>
// DECISION: a port instead of ILogger, because Domain.Impl may reference only the Contracts and the DI abstractions
// (DependencyConventionTests). Rejected: adding Microsoft.Extensions.Logging.Abstractions (no new packages).
public interface IAnalystRunDiagnostics
{
    /// <summary>
    /// The repository context provider failed with something other than <c>Projects.RepositoryNotSynced</c>; the run continues
    /// with "No repository linked". Log at Warning with the run id and the error code only: never the request query or content.
    /// </summary>
    void RepositoryContextUnavailable(AgentRunId runId, string errorCode);
}
