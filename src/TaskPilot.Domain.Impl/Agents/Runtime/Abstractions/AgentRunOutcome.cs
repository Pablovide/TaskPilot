using TaskPilot.Domain.Agents.Runs;

namespace TaskPilot.Domain.Agents.Runtime.Abstractions;

/// <summary>
/// The terminal decision a handler (or <see cref="IStructuredCallHelper"/>) returns to the executor, which maps it to
/// <c>Succeed</c> / <c>Fail</c> / <c>Escalate</c> / <c>Cancel</c> on the run. A reason is always one of the sanitized
/// <see cref="AgentRunReasons"/> texts (or another fixed text without model output, prompts, exception messages or secrets).
/// </summary>
public sealed record AgentRunOutcome
{
    private AgentRunOutcome(AgentRunOutcomeKind kind, string? reason, EscalationKind? escalationKind)
    {
        Kind = kind;
        Reason = reason;
        EscalationKind = escalationKind;
    }

    public AgentRunOutcomeKind Kind { get; }

    /// <summary>Set for Failed and Escalated; null otherwise.</summary>
    public string? Reason { get; }

    /// <summary>Set only for Escalated.</summary>
    public EscalationKind? EscalationKind { get; }

    public bool IsSuccess => Kind == AgentRunOutcomeKind.Succeeded;

    public static AgentRunOutcome Succeeded() => new(AgentRunOutcomeKind.Succeeded, null, null);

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

    /// <summary>The run ends Cancelled by the human who requested it; partial results are discarded (R5).</summary>
    public static AgentRunOutcome Cancelled() => new(AgentRunOutcomeKind.Cancelled, null, null);
}
