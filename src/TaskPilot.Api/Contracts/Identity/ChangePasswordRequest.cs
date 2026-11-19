using System.ComponentModel.DataAnnotations;

namespace TaskPilot.Api.Contracts.Identity;

public sealed record ChangePasswordRequest
{
    [StringLength(128, MinimumLength = 1)]
    public required string CurrentPassword { get; init; }

    // DECISION: no length attributes; the service owns the 12..128 rule so the answer is the contract's Identity.PasswordPolicy.
    public required string NewPassword { get; init; }
}
