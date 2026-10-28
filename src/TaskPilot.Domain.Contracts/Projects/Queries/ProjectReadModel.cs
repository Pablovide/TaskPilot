using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Projects.Queries;

public sealed record ProjectReadModel(Guid Id, string Name, string Key, string Description, DateTimeOffset CreatedAt,
    bool Archived, bool HasRepository, Role Role, int MemberCount, int OpenTaskCount, int TotalTaskCount,
    DateTimeOffset? LastActivityAt);
