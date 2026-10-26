namespace TaskPilot.Api.Contracts.Tasks;

public sealed record PromoteTaskRequest
{
    public required Guid RefinementRoundId { get; init; }
}
