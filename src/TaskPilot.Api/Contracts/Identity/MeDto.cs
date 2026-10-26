using System.ComponentModel.DataAnnotations;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Api.Contracts.Identity;

public sealed record MeDto
{
    public required Guid Id { get; init; }

    [StringLength(254)]
    public required string Email { get; init; }

    [StringLength(100, MinimumLength = 1)]
    public required string DisplayName { get; init; }

    public required Role Role { get; init; }

    public required bool IsActive { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}
