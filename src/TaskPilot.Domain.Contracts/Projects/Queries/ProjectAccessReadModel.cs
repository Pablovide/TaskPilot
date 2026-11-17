namespace TaskPilot.Domain.Projects.Queries;

public sealed record ProjectAccessReadModel(Guid TeamId, Guid GrantedBy, DateTimeOffset GrantedAt);
