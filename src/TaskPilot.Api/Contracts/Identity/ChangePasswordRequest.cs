using System.ComponentModel.DataAnnotations;

namespace TaskPilot.Api.Contracts.Identity;

public sealed record ChangePasswordRequest
{
    [StringLength(128, MinimumLength = 1)]
    public required string CurrentPassword { get; init; }

    [StringLength(128, MinimumLength = 12)]
    public required string NewPassword { get; init; }
}
