using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Identity.Users;

public sealed record UserCreated(UserId UserId, UserId CreatedBy, Role Role, DateTimeOffset OccurredAt) : IDomainEvent;
