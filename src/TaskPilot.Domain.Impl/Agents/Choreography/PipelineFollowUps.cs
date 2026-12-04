using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Agents.Choreography;

/// <summary>
/// The business failures of the choreography handlers in the current unit of work (C16), keyed by run: the
/// <c>AgentRunFinished</c> activity handler reads it and writes <c>followUp = "not-applied:&lt;error code&gt;"</c> on its entry.
/// </summary>
/// <remarks>
/// DECISION: a scoped note instead of a second activity entry (C16: "no extra entry type") or a change to an append-only entry.
/// It works because the dispatcher runs the handlers of one event in full-type-name order (ADR 0086): every
/// <c>TaskPilot.Domain.Agents.Choreography.*</c> handler runs before <c>TaskPilot.Domain.Tasks.Activity.AgentRunFinishedActivityHandler</c>
/// for the same <c>AgentRunStatusChanged</c>. Only the first failure of a run is kept (one terminal transition, one follow-up).
/// </remarks>
public sealed class PipelineFollowUps
{
    /// <summary>The prefix of a follow-up value.</summary>
    public const string NotAppliedPrefix = "not-applied:";

    private readonly Dictionary<AgentRunId, string> _byRun = [];

    /// <summary>Records that the follow-up of <paramref name="runId"/> was not applied because of <paramref name="error"/>.</summary>
    public void NotApplied(AgentRunId runId, DomainError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        _byRun.TryAdd(runId, NotAppliedPrefix + error.Code);
    }

    /// <summary>The follow-up value of <paramref name="runId"/>, or null when every follow-up was applied.</summary>
    public string? For(AgentRunId runId) => _byRun.GetValueOrDefault(runId);
}
