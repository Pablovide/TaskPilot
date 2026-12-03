using Microsoft.Extensions.Logging;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Infrastructure.Ai;

/// <summary><see cref="IAgentRunLog"/> over <c>ILogger</c>. <see cref="Detail"/> writes only when the host is Development (3.6 R6).</summary>
public sealed partial class LoggerAgentRunLog(ILogger<LoggerAgentRunLog> logger, bool isDevelopment) : IAgentRunLog
{
    public void LlmCall(AgentRunId runId, int runAttempt, int callNumber, string? model, TokenUsage? usage, TimeSpan latency, string outcome) =>
        LogLlmCall(runId, callNumber, runAttempt, model ?? "unknown", usage?.Input ?? 0, usage?.Output ?? 0, (long)latency.TotalMilliseconds, outcome);

    public void Information(string eventName, AgentRunId? runId = null, string? detail = null) =>
        LogInformation(eventName, runId, detail ?? string.Empty);

    public void Warning(string eventName, AgentRunId? runId = null, string? detail = null) =>
        LogWarning(eventName, runId, detail ?? string.Empty);

    public void Detail(AgentRunId runId, string kind, string text)
    {
        if (isDevelopment && logger.IsEnabled(LogLevel.Debug))
        {
            LogDetail(runId, kind, text);
        }
    }

    [LoggerMessage(Level = LogLevel.Information,
        Message = "LLM call run {AgentRunId} call {Call} run attempt {RunAttempt} model {Model} tokens in {TokensIn} out {TokensOut} latency {LatencyMs} ms outcome {Outcome}")]
    private partial void LogLlmCall(AgentRunId agentRunId, int call, int runAttempt, string model, long tokensIn, long tokensOut, long latencyMs, string outcome);

    [LoggerMessage(Level = LogLevel.Information, Message = "Agent runtime {EventName} run {AgentRunId} {Detail}")]
    private partial void LogInformation(string eventName, AgentRunId? agentRunId, string detail);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Agent runtime {EventName} run {AgentRunId} {Detail}")]
    private partial void LogWarning(string eventName, AgentRunId? agentRunId, string detail);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Agent run {AgentRunId} {Kind}: {Text}")]
    private partial void LogDetail(AgentRunId agentRunId, string kind, string text);
}
