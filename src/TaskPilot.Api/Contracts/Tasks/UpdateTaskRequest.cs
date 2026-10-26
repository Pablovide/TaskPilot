namespace TaskPilot.Api.Contracts.Tasks;

/// <summary>Merge patch. Only <c>Position</c> is editable today.</summary>
public sealed record UpdateTaskRequest
{
    public double? Position { get; init; }
}
