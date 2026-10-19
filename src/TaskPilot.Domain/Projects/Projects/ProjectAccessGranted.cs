using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;

namespace TaskPilot.Domain.Projects.Projects;

public sealed record ProjectAccessGranted(ProjectId ProjectId, TeamId TeamId, UserId GrantedBy, DateTimeOffset OccurredAt)
    : IDomainEvent;
