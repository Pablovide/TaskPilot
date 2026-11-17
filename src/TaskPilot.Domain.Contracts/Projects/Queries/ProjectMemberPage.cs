namespace TaskPilot.Domain.Projects.Queries;

/// <summary>One page of project members; <see cref="NextCursor"/> is null on the last page.</summary>
public sealed record ProjectMemberPage(IReadOnlyList<ProjectMemberReadModel> Items, string? NextCursor);
