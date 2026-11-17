using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Identity.Queries;

/// <summary>A user as the administrator list and detail read it (no password hash, no refresh tokens).</summary>
public sealed record UserReadModel(Guid Id, string Email, string DisplayName, Role Role, bool IsActive, DateTimeOffset CreatedAt);
