using System.ComponentModel.DataAnnotations;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Api.Contracts.Admin;

public sealed record CreateUserRequest
{
    [StringLength(254)]
    public required string Email { get; init; }

    [StringLength(100, MinimumLength = 1)]
    public required string DisplayName { get; init; }

    // DECISION: no length attributes; the service owns the 12..128 rule so the answer is the contract's Identity.PasswordPolicy.
    public required string Password { get; init; }

    public required Role Role { get; init; }
}
