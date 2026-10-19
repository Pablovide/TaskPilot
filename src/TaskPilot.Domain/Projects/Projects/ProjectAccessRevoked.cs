using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;

namespace TaskPilot.Domain.Projects.Projects;

// DECISION: the revoking admin is not carried because RevokeAccess takes only the role, not a user id.
public sealed record ProjectAccessRevoked(ProjectId ProjectId, TeamId TeamId, DateTimeOffset OccurredAt) : IDomainEvent;
