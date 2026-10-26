namespace TaskPilot.Api.Contracts.Common;

/// <summary>Cursor-paginated collection envelope (contract R9).</summary>
public sealed record CursorPage<T>(IReadOnlyList<T> Items, string? NextCursor);
