using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Agents.Runs;

/// <summary>
/// Structured log of the agent runtime and the agents application services (3.6 R6). Domain.Impl has no logging package (no
/// package may be added), so it logs through this port; Infrastructure implements it with <c>ILogger</c>.
/// Rules: <see cref="LlmCall"/>, <see cref="Information"/> and <see cref="Warning"/> never receive prompts, model output, exception
/// messages or secrets (only ids, counts, codes and fixed event names). Prompt and output text goes only to <see cref="Detail"/>,
/// which writes at Debug and only when the host runs in Development.
/// </summary>
public interface IAgentRunLog
{
    /// <summary>
    /// One provider call: run id, the run attempt (<c>AgentRun.Attempt</c>), the call number inside the structured call (1..n, <c>callNumber</c>),
    /// model, tokens in/out, latency and the outcome class (e.g. Success, InvalidOutput).
    /// </summary>
    void LlmCall(AgentRunId runId, int runAttempt, int callNumber, string? model, TokenUsage? usage, TimeSpan latency, string outcome);

    /// <summary>A runtime event at Information: a fixed event name plus an optional sanitized detail (codes, counts).</summary>
    void Information(string eventName, AgentRunId? runId = null, string? detail = null);

    /// <summary>A runtime event at Warning: a fixed event name plus an optional sanitized detail (codes, counts).</summary>
    void Warning(string eventName, AgentRunId? runId = null, string? detail = null);

    /// <summary>Prompt or output text; Debug level, written only in Development. Never call it with secrets.</summary>
    void Detail(AgentRunId runId, string kind, string text);
}
