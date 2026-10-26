using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Api.Contracts.Admin;

public sealed record ChangeRoleRequest
{
    public required Role Role { get; init; }
}
