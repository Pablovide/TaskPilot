using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;

namespace TaskPilot.Domain.Identity.Teams;

public sealed record TeamCreated(TeamId TeamId, DateTimeOffset OccurredAt) : IDomainEvent;
