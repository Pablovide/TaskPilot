using System.ComponentModel.DataAnnotations;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Api.Contracts.Agents;

public sealed record AddTaskSummaryRequest
{
    [StringLength(4000, MinimumLength = 1)]
    public required string Body { get; init; }

    public required SummaryOutcome Outcome { get; init; }
}
