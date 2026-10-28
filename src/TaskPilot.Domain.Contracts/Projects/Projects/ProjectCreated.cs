using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;

namespace TaskPilot.Domain.Projects.Projects;

public sealed record ProjectCreated(ProjectId ProjectId, DateTimeOffset OccurredAt) : IDomainEvent;
