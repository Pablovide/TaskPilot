using System.ComponentModel.DataAnnotations;

namespace TaskPilot.Api.Contracts.Identity;

public sealed record LoginRequest
{
    [StringLength(254)]
    public required string Email { get; init; }

    [StringLength(128, MinimumLength = 1)]
    public required string Password { get; init; }
}
