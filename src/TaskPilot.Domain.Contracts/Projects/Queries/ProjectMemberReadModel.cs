namespace TaskPilot.Domain.Projects.Queries;

public sealed record ProjectMemberReadModel(Guid Id, string DisplayName, bool IsActive);
