namespace TaskPilot.Domain.Tasks.Commands;

/// <summary>Merge patch of UpdateTask (K8): an absent field is unchanged, <c>Title = null</c> is refused, <c>Description = null</c> clears it.</summary>
public sealed record UpdateTaskInput(bool HasTitle, string? Title, bool HasDescription, string? Description, decimal? Position);
