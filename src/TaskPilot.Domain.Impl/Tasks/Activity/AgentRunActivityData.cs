using System.Buffers;
using System.Text;
using System.Text.Json;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Domain.Tasks.Activity;

/// <summary>
/// Serializer of the agent-run entries of <c>docs/domain/activity.md</c> (C16, schema v1), same rules as <see cref="ActivityData"/>:
/// one compact object, camelCase, <c>v</c> first, optional fields omitted, enums by name. It only takes ids, enums, numbers and
/// the run's fixed reason texts (C4), never model output or prompts.
/// </summary>
internal static class AgentRunActivityData
{
    /// <summary>Characters of a commit id shown to people.</summary>
    public const int ShortCommitLength = 7;

    private const int SchemaVersion = 1;

    public static string Queued(AgentRunKind kind, int tokenBudget) => Build(w =>
    {
        w.WriteString("kind", kind.ToString());
        w.WriteNumber("tokenBudget", tokenBudget);
    });

    /// <summary>AgentRunRetried (C8): <c>{runId, kind, previousRunId?}</c>.</summary>
    public static string Retried(AgentRunId runId, AgentRunKind kind, AgentRunId? previousRunId) => Build(w =>
    {
        w.WriteString("runId", runId.Value.ToString("D"));
        w.WriteString("kind", kind.ToString());
        if (previousRunId is { } previous)
        {
            w.WriteString("previousRunId", previous.Value.ToString("D"));
        }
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
        string? promptTemplate,
        PipelineProfile? profile = null,
        int? reviewCycles = null,
        int? testCycles = null,
        string? followUp = null) => Build(w =>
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

        // C14, C16: Pipeline runs only (the caller passes null for an Analyst run).
        if (profile is { } pipelineProfile)
        {
            w.WriteString("profile", pipelineProfile.ToString());
        }

        if (reviewCycles is { } cycles)
        {
            w.WriteNumber("reviewCycles", cycles);
        }

        // Full runs only: a Minimal run has no tester.
        if (testCycles is { } testLoops)
        {
            w.WriteNumber("testCycles", testLoops);
        }

        if (!string.IsNullOrWhiteSpace(followUp))
        {
            w.WriteString("followUp", followUp);
        }
    });

    /// <summary>
    /// AgentStageCompleted (C14): <c>{runId, stage, cycle, outcome, findings[], tokens:{input,output,total}, promptTemplate?}</c>.
    /// The stage output (model text) is never part of the entry.
    /// </summary>
    public static string StageCompleted(
        AgentRunId runId,
        PipelineStage stage,
        int cycle,
        StageOutcome outcome,
        ReviewFindingKinds findings,
        TokenUsage tokens,
        string? promptTemplate) => Build(w =>
    {
        w.WriteString("runId", runId.Value.ToString("D"));
        w.WriteString("stage", stage.ToString());
        w.WriteNumber("cycle", cycle);
        w.WriteString("outcome", outcome.ToString());
        w.WriteStartArray("findings");
        foreach (var kind in new[] { ReviewFindingKinds.Design, ReviewFindingKinds.Pattern, ReviewFindingKinds.Other })
        {
            if ((findings & kind) != ReviewFindingKinds.None)
            {
                w.WriteStringValue(kind.ToString());
            }
        }

        w.WriteEndArray();
        w.WriteStartObject("tokens");
        w.WriteNumber("input", tokens.Input);
        w.WriteNumber("output", tokens.Output);
        w.WriteNumber("total", tokens.Total);
        w.WriteEndObject();
        if (!string.IsNullOrWhiteSpace(promptTemplate))
        {
            w.WriteString("promptTemplate", promptTemplate);
        }
    });

    /// <summary>AgentChangesDelivered (G7): <c>{runId, branch, commit, pullRequestNumber?, pullRequestUrl?}</c>, the commit shortened.</summary>
    public static string Delivered(AgentRunId runId, BranchName branch, CommitSha commit, int? pullRequestNumber, Uri? pullRequestUrl) =>
        Build(w =>
        {
            w.WriteString("runId", runId.Value.ToString("D"));
            w.WriteString("branch", branch.Value);
            w.WriteString("commit", commit.Value[..ShortCommitLength]);
            if (pullRequestNumber is { } number)
            {
                w.WriteNumber("pullRequestNumber", number);
            }

            if (pullRequestUrl is not null)
            {
                w.WriteString("pullRequestUrl", pullRequestUrl.AbsoluteUri);
            }
        });

    /// <summary>AgentDeliveryFailed (G7): <c>{runId, status, failureCode}</c>, both by name; readers have the texts.</summary>
    public static string DeliveryFailed(AgentRunId runId, AgentDeliveryStatus status, AgentDeliveryFailure failureCode) => Build(w =>
    {
        w.WriteString("runId", runId.Value.ToString("D"));
        w.WriteString("status", status.ToString());
        w.WriteString("failureCode", failureCode.ToString());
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
