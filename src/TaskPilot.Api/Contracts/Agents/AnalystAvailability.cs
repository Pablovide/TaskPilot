using System.ComponentModel.DataAnnotations;

namespace TaskPilot.Api.Contracts.Agents;

/// <summary>
/// Whether QueueAnalystRun would be accepted now (task 3.6, C14). <c>Reason</c> is the 409 code the queue would answer first
/// (contract enum <c>AnalystQueueBlocker</c>), null when <c>CanQueue</c> is true.
/// </summary>
public sealed record AnalystAvailability(
    bool CanQueue,
    string? Reason,
    Guid? ActiveRunId,
    [property: Range(0, int.MaxValue)] int RoundsUsed,
    [property: Range(1, 10)] int MaxRounds);
