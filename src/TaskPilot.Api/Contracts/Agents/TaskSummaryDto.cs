using TaskPilot.Api.Contracts.Common;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Api.Contracts.Agents;

public sealed record TaskSummaryDto(Guid Id, ActorDto Author, string Body, SummaryOutcome Outcome, DateTimeOffset At);
