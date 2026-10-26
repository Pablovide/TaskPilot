using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Api.Contracts.Tasks;

public sealed record AddLinkRequest
{
    public required Guid TargetTaskId { get; init; }

    public LinkType? LinkType { get; init; }
}
