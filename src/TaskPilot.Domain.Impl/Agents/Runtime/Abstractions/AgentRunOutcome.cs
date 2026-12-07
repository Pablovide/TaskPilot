using TaskPilot.Domain.Agents.Runs;

namespace TaskPilot.Domain.Agents.Runtime.Abstractions;

/// <summary>
/// The terminal decision a handler (or <see cref="IStructuredCallHelper"/>) returns to the executor, which maps it to
/// <c>Succeed</c> / <c>Fail</c> / <c>Escalate</c> / <c>Cancel</c> on the run. A reason is always one of the sanitized
/// <see cref="AgentRunReasons"/> texts (or another fixed text without model output, prompts, exception messages or secrets).
/// </summary>
public sealed record AgentRunOutcome
{
    private AgentRunOutcome(
        AgentRunOutcomeKind kind,
        string? reason,
        EscalationKind? escalationKind,
        ChangeProposal? proposal = null,
        IAgentRunEffects? effects = null)
    {
        Kind = kind;
        Reason = reason;
        EscalationKind = escalationKind;
        Proposal = proposal;
        Effects = effects;
    }

    public AgentRunOutcomeKind Kind { get; }

    /// <summary>Set for Failed and Escalated, and for a Cancelled the agent decided itself; null otherwise.</summary>
    public string? Reason { get; }

    /// <summary>Set only for Escalated.</summary>
    public EscalationKind? EscalationKind { get; }

    /// <summary>Succeeded only: the change proposal the executor passes to <c>AgentRun.Succeed</c> (a Pipeline run needs one).</summary>
    public ChangeProposal? Proposal { get; }

    /// <summary>
    /// Succeeded only: the business effects, applied by the executor on fresh tracked state and committed with <c>Succeed</c>
    /// (R8, review 1 R1-01). Null when the run has nothing to write besides its terminal transition.
    /// </summary>
    public IAgentRunEffects? Effects { get; }

    /// <summary>The sanitized detail stored with the terminal reason (C15); never prompt or model output beyond it.</summary>
    public string? Detail { get; private init; }

    public bool IsSuccess => Kind == AgentRunOutcomeKind.Succeeded;

    /// <summary>The same outcome with <see cref="Detail"/>.</summary>
    public AgentRunOutcome WithDetail(string? detail) => this with { Detail = detail };

    /// <summary>The run succeeds; see <see cref="Proposal"/> and <see cref="Effects"/>.</summary>
    public static AgentRunOutcome Succeeded(ChangeProposal? proposal = null, IAgentRunEffects? effects = null) =>
        new(AgentRunOutcomeKind.Succeeded, null, null, proposal, effects);

    public static AgentRunOutcome Failed(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        return new(AgentRunOutcomeKind.Failed, reason, null);
    }

    public static AgentRunOutcome Escalated(EscalationKind kind, string reason)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown escalation kind.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        return new(AgentRunOutcomeKind.Escalated, reason, kind);
    }

    /// <summary>
    /// The run ends Cancelled and partial results are discarded (R5): by the human who requested it (no reason), or by the agent
    /// itself with a sanitized <paramref name="reason"/> (ADR 0139).
    /// </summary>
    public static AgentRunOutcome Cancelled(string? reason = null) => new(AgentRunOutcomeKind.Cancelled, reason, null);
}
