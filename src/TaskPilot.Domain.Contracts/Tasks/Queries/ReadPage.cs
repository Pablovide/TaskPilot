namespace TaskPilot.Domain.Tasks.Queries;

/// <summary>One page of a cursor-paginated read; <see cref="NextCursor"/> is null on the last page.</summary>
public sealed record ReadPage<T>(IReadOnlyList<T> Items, string? NextCursor);
