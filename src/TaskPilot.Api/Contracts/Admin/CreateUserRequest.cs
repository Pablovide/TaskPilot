using System.ComponentModel.DataAnnotations;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Api.Contracts.Admin;

public sealed record CreateUserRequest
{
    [StringLength(254)]
    public required string Email { get; init; }

    [StringLength(100, MinimumLength = 1)]
    public required string DisplayName { get; init; }

    [StringLength(128, MinimumLength = 12)]
    public required string Password { get; init; }

    public required Role Role { get; init; }
}
