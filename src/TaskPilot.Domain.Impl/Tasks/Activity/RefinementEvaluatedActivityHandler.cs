using System.Buffers;
using System.Text;
using System.Text.Json;
using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Tasks.Activity;

/// <summary>
/// RefinementRoundEvaluated to ActivityType.RefinementEvaluated (R6, C16), data
/// <c>{"v":1,"roundNumber","outcome","proposedScore","confirmedScore"?,"questions"}</c>. The actor is the agent (the event's).
/// No rationale, question or answer text is stored: the entry is metadata only (ADR 0089).
/// </summary>
public sealed class RefinementEvaluatedActivityHandler(IActivityEntryRepository activity) : IDomainEventHandler<RefinementRoundEvaluated>
{
    /// <summary>The value of <c>promotion</c> on the entry the analyst adds when <c>PromoteToToDo</c> fails (R8).</summary>
    public const string PromotionFailed = "Failed";

    public Task<Result> HandleAsync(RefinementRoundEvaluated domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        return ActivityEntryWriter.AddAsync(
            activity, domainEvent.TaskItemId, domainEvent.Actor, ActivityType.RefinementEvaluated,
            Data(domainEvent.RoundNumber, domainEvent.Outcome, domainEvent.ProposedScore.Value, domainEvent.ConfirmedScore?.Value,
                domainEvent.QuestionCount, promotionError: null),
            domainEvent.OccurredAt, cancellationToken);
    }

    // DECISION (C16 + R8 promotion failure): a failed automatic promotion is recorded as a second RefinementEvaluated entry with
    // the same fields plus "promotion":"Failed" and "error" (the domain error code, e.g. "Tasks.Blocked"), so no ActivityType is
    // added. Rejected: a StatusChanged entry (it would read as a status change that did not happen). Built here, not in the
    // shared ActivityData, so the C16 shape has one writer.
    /// <summary>The v1 data of a RefinementEvaluated entry; <paramref name="promotionError"/> is set only for a failed promotion.</summary>
    internal static string Data(
        int roundNumber, RefinementOutcome outcome, int proposedScore, int? confirmedScore, int questions, string? promotionError)
    {
        var buffer = new ArrayBufferWriter<byte>(128);
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteNumber("v", 1);
            writer.WriteNumber("roundNumber", roundNumber);
            writer.WriteString("outcome", outcome.ToString());
            writer.WriteNumber("proposedScore", proposedScore);
            if (confirmedScore is { } confirmed)
            {
                writer.WriteNumber("confirmedScore", confirmed);
            }

            writer.WriteNumber("questions", questions);
            if (promotionError is not null)
            {
                writer.WriteString("promotion", PromotionFailed);
                writer.WriteString("error", promotionError);
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }
}
