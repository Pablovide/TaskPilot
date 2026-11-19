namespace TaskPilot.Domain.Identity.Teams.Queries;

public sealed record TeamMemberReadModel(Guid UserId, DateTimeOffset JoinedAt);
