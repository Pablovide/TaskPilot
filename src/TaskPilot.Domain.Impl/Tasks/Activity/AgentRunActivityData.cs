using System.Buffers;
using System.Text;
using System.Text.Json;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tasks.Activity;

/// <summary>
/// Serializer of the agent-run entries of <c>docs/domain/activity.md</c> (C16, schema v1), same rules as <see cref="ActivityData"/>:
/// one compact object, camelCase, <c>v</c> first, optional fields omitted, enums by name. It only takes ids, enums, numbers and
/// the run's fixed reason texts (C4), never model output or prompts.
/// </summary>
internal static class AgentRunActivityData
{
    private const int SchemaVersion = 1;

    public static string Queued(AgentRunKind kind, int tokenBudget) => Build(w =>
    {
        w.WriteString("kind", kind.ToString());
        w.WriteNumber("tokenBudget", tokenBudget);
    });

    public static string Started(AgentRunKind kind, int attempt) => Build(w =>
    {
        w.WriteString("kind", kind.ToString());
        w.WriteNumber("attempt", attempt);
    });

    public static string Finished(
        AgentRunKind kind,
        AgentRunStatus status,
        EscalationKind? escalationKind,
        string? reason,
        TokenUsage tokens,
        long durationMs,
        string? promptTemplate) => Build(w =>
    {
        w.WriteString("kind", kind.ToString());
        w.WriteString("status", status.ToString());
        if (escalationKind is { } escalation)
        {
            w.WriteString("escalationKind", escalation.ToString());
        }

        if (!string.IsNullOrWhiteSpace(reason))
        {
            w.WriteString("reason", reason);
        }

        w.WriteStartObject("tokens");
        w.WriteNumber("input", tokens.Input);
        w.WriteNumber("output", tokens.Output);
        w.WriteNumber("total", tokens.Total);
        w.WriteEndObject();
        w.WriteNumber("durationMs", durationMs);
        if (!string.IsNullOrWhiteSpace(promptTemplate))
        {
            w.WriteString("promptTemplate", promptTemplate);
        }
    });

    private static string Build(Action<Utf8JsonWriter> body)
    {
        var buffer = new ArrayBufferWriter<byte>(160);
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteNumber("v", SchemaVersion);
            body(writer);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }
}
