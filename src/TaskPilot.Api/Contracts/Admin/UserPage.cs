namespace TaskPilot.Api.Contracts.Admin;

public sealed record UserPage
{
    public required IReadOnlyList<UserDto> Items { get; init; }

    public required string? NextCursor { get; init; }
}
