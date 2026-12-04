using System.ComponentModel.DataAnnotations;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Api.Contracts.Agents;

/// <summary>A summary of the task memory (C20); <see cref="RunId"/> is the pipeline run it closes, null for a human note.</summary>
public sealed record TaskSummaryDto(
    Guid Id,
    ActorDto Author,
    [property: StringLength(4000)] string Body,
    SummaryOutcome Outcome,
    DateTimeOffset At,
    Guid? RunId);
