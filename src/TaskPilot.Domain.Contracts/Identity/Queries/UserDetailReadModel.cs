namespace TaskPilot.Domain.Identity.Queries;

/// <summary>A user plus the teams they belong to, ordered by team name (GetUser, task 3.2 U5).</summary>
public sealed record UserDetailReadModel(UserReadModel User, IReadOnlyList<UserTeamReadModel> Teams);
